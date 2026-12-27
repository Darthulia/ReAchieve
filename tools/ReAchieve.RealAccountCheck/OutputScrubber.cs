using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ReAchieve.Core.Security;

namespace ReAchieve.RealAccountCheck;

/// <summary>
/// Last line of defence for everything the tool prints. Removes the known secrets (the resolved key and SteamID) in raw,
/// percent-encoded, HTML-encoded, base64, base64url and hex forms, then anything that merely looks like a key or a
/// SteamID64, then the query-parameter forms the shared <see cref="SecretRedactor"/> knows.
/// </summary>
public sealed partial class OutputScrubber
{
    public const string Replacement = "[removed]";

    private readonly string[] _needles;

    public OutputScrubber(IEnumerable<string?> secrets)
    {
        var needles = new List<string>();
        foreach (var secret in secrets)
        {
            if (string.IsNullOrEmpty(secret))
            {
                continue;
            }

            var bytes = Encoding.UTF8.GetBytes(secret);
            var b64 = Convert.ToBase64String(bytes);
            needles.AddRange(
            [
                secret,
                Uri.EscapeDataString(secret),
                WebUtility.HtmlEncode(secret),
                WebUtility.UrlEncode(secret),
                b64,
                b64.TrimEnd('='),
                b64.TrimEnd('=').Replace('+', '-').Replace('/', '_'),
                Convert.ToHexString(bytes),
            ]);
        }

        // Longest first so a long form is not left half-replaced by a shorter one.
        _needles = [.. needles.Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length)];
    }

    public string Scrub(string text)
    {
        foreach (var needle in _needles)
        {
            text = text.Replace(needle, Replacement, StringComparison.OrdinalIgnoreCase);
        }

        text = SecretRedactor.Redact(text) ?? string.Empty;
        text = SteamIdShape().Replace(text, Replacement);
        return KeyShape().Replace(text, Replacement);
    }

    [GeneratedRegex(@"(?<!\d)7656119\d{10}(?!\d)")]
    private static partial Regex SteamIdShape();

    [GeneratedRegex(@"(?<![0-9A-Za-z])[0-9A-Fa-f]{32}(?![0-9A-Za-z])")]
    private static partial Regex KeyShape();
}
