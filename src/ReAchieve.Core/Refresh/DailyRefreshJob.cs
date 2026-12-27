using ReAchieve.Core.Configuration;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Stores;

namespace ReAchieve.Core.Refresh;

/// <summary>What one check of the daily job came to.</summary>
public enum DailyCheck
{
    /// <summary>The daily refresh is turned off.</summary>
    Disabled,

    /// <summary>No API key is configured.</summary>
    NoApiKey,

    /// <summary>There is no profile to refresh, or it is not in the profile list yet.</summary>
    NoProfile,

    /// <summary>Already done today, too early, or cooling down after a failure.</summary>
    NotDue,

    /// <summary>Another bulk refresh is running.</summary>
    Busy,

    Refreshed,

    /// <summary>The refresh was run and was aborted or failed.</summary>
    Failed,
}

/// <summary>One check of the daily job: runs a hard refresh if one is due.</summary>
public interface IDailyRefreshJob
{
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    Task<DailyCheck> CheckAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// The daily job (SPEC 5.3). It refreshes the profile selected in the UI, or the configured SteamID while none is
/// selected. Whether it is due comes from the stored refresh log, so it holds across restarts; a failure that could
/// not be logged is remembered for as long as the app runs. Register as a singleton; checks must not overlap.
/// </summary>
public sealed class DailyRefreshJob(
    IRefreshService refresh,
    IRefreshLogStore refreshLog,
    ISettingsStore settingsStore,
    IProfileStore profiles,
    IActiveProfile activeProfile,
    ISteamCredentialResolver credentials,
    DailyRefreshPolicy policy,
    TimeProvider time) : IDailyRefreshJob
{
    // Failures seen by this process, by profile.
    private readonly Dictionary<string, DateTime> _failures = [];

    public async Task<DailyCheck> CheckAsync(CancellationToken cancellationToken = default)
    {
        var settings = await settingsStore.LoadAsync(cancellationToken);
        if (!settings.DailyRefreshEnabled)
        {
            return DailyCheck.Disabled;
        }

        // A key that is set but malformed goes on: the refresh then says what is wrong.
        if (credentials.ResolveApiKey().Status == SecretStatus.NotSet)
        {
            return DailyCheck.NoApiKey;
        }

        var profileId = activeProfile.ProfileId ?? credentials.ResolveSteamId().Value;
        if (profileId is null || !await profiles.ExistsAsync(profileId, cancellationToken))
        {
            return DailyCheck.NoProfile;
        }

        var success = await refreshLog.FindLastSuccessfulHardAsync(profileId, cancellationToken);
        var lastFailure = await LastFailureAsync(profileId, success, cancellationToken);
        if (!policy.IsDue(settings, success?.StartedAt, lastFailure))
        {
            return DailyCheck.NotDue;
        }

        var summary = await refresh.RunDailyAsync(profileId, lastFailure is not null, cancellationToken);
        if (!summary.Started)
        {
            return DailyCheck.Busy;
        }

        if (summary.Outcome == RefreshOutcome.Succeeded)
        {
            _failures.Remove(profileId);
            return DailyCheck.Refreshed;
        }

        _failures[profileId] = time.GetUtcNow().UtcDateTime;
        return DailyCheck.Failed;
    }

    // When the latest hard refresh failed, unless one has succeeded since; else null.
    private async Task<DateTime?> LastFailureAsync(
        string profileId, RefreshLog? success, CancellationToken cancellationToken)
    {
        var latest = await refreshLog.FindLastFinishedHardAsync(profileId, cancellationToken);
        DateTime? logged = latest is { Outcome: RefreshOutcome.Failed or RefreshOutcome.Aborted }
            ? latest.FinishedAt ?? latest.StartedAt
            : null;

        if (_failures.TryGetValue(profileId, out var remembered))
        {
            if (success is not null && success.StartedAt >= remembered)
            {
                _failures.Remove(profileId);
            }
            else if (logged is null || remembered > logged)
            {
                return remembered;
            }
        }

        return logged;
    }
}
