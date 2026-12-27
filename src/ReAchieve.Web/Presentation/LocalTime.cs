using System.Globalization;

namespace ReAchieve.Web.Presentation;

/// <summary>
/// Shared timestamp display (SPEC 5.2). Times are stored in UTC and shown in local time, without a time-zone suffix.
/// The app runs on the owner's machine and renders on the server, so "local" is the machine's time zone; no
/// browser script is needed for it. A value whose kind is unspecified is read as UTC.
/// </summary>
public static class LocalTime
{
    /// <summary>The one format used everywhere, for example <c>2026-12-16 09:30</c>.</summary>
    public const string Pattern = "yyyy-MM-dd HH:mm";

    /// <summary>Shows a UTC instant in the machine's local time zone.</summary>
    public static string Show(DateTime utc) => Show(utc, TimeZoneInfo.Local);

    /// <summary>Shows a UTC instant in <paramref name="zone"/>. Used by tests; the UI uses <see cref="Show(DateTime)"/>.</summary>
    public static string Show(DateTime utc, TimeZoneInfo zone)
    {
        var universal = utc.Kind == DateTimeKind.Local
            ? utc.ToUniversalTime()
            : DateTime.SpecifyKind(utc, DateTimeKind.Utc);

        return TimeZoneInfo.ConvertTimeFromUtc(universal, zone).ToString(Pattern, CultureInfo.InvariantCulture);
    }

    /// <summary>As <see cref="Show(DateTime)"/>, or null when there is no time.</summary>
    public static string? ShowOrNull(DateTime? utc) => utc is null ? null : Show(utc.Value);
}
