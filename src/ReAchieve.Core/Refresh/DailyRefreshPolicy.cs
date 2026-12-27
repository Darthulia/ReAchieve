using ReAchieve.Core.Settings;

namespace ReAchieve.Core.Refresh;

/// <summary>
/// When the daily hard refresh is due (SPEC 5.3, D12): no successful hard refresh on the current local calendar day,
/// the earliest time of day has passed, and no failure within the last hour. The local day and time of day come from
/// <see cref="TimeProvider.LocalTimeZone"/>; stored times are UTC.
/// </summary>
public sealed class DailyRefreshPolicy(TimeProvider time)
{
    public static readonly TimeSpan CoolDown = TimeSpan.FromHours(1);

    /// <param name="settings">The settings in effect.</param>
    /// <param name="lastSuccess">Start (UTC) of the latest successful hard refresh, if any.</param>
    /// <param name="lastFailure">End (UTC) of the latest hard refresh that failed, if nothing succeeded after it.</param>
    public bool IsDue(AppSettings settings, DateTime? lastSuccess, DateTime? lastFailure)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.DailyRefreshEnabled)
        {
            return false;
        }

        var now = time.GetUtcNow().UtcDateTime;

        // A failure "in the future" means the clock was set back; it must not block until the clock catches up.
        if (lastFailure is { } failed && failed <= now && now - failed < CoolDown)
        {
            return false;
        }

        var local = Local(now);
        if (TimeOnly.FromDateTime(local) < settings.DailyEarliestTime)
        {
            return false;
        }

        return lastSuccess is not { } succeeded || Local(succeeded).Date != local.Date;
    }

    private DateTime Local(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), time.LocalTimeZone);
}
