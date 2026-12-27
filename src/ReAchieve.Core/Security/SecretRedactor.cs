using System.Text.RegularExpressions;

namespace ReAchieve.Core.Security;

/// <summary>
/// THE redaction helper (SPEC 5.1, 5.9). Replaces the value of the <c>key</c> (Steam API key) and <c>steamid</c>
/// (SteamID64) query parameters wherever they appear in a URL or in text containing a URL. It is used by the Steam
/// client's logging handler, by <see cref="Steam.SteamApiException"/> when a message is created, and by the log sink
/// safety net, so there is exactly one rule. No network or logging dependency: Core stays dependency free.
/// </summary>
public static partial class SecretRedactor
{
    public const string Placeholder = "REDACTED";

    // A parameter name preceded by "?", "&", ";" (also the HTML-escaped "&amp;" and the percent-encoded "%3F" / "%26", so a
    // URL nested inside another URL is covered), then "=" or "%3D", then everything up to the next delimiter. "apikey="
    // and "mykey=" are untouched. Known limits: JSON-style ("\"key\":\"..\"") and space-separated forms are not matched;
    // nothing logs bodies, and a bare key value outside a parameter cannot be recognised.
    [GeneratedRegex(@"(?<=[?&;]|%3F|%26|amp;)(?<name>key|steamids?)(?:=|%3D)(?:(?!%26)[^&#\s""'<>)\]])*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretParameter();

    public static string? Redact(string? text) =>
        string.IsNullOrEmpty(text) ? text : SecretParameter().Replace(text, m => m.Groups["name"].Value + "=" + Placeholder);

    public static string Redact(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        return Redact(uri.OriginalString)!;
    }
}
