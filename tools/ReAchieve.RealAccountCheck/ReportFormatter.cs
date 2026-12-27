using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ReAchieve.RealAccountCheck;

/// <summary>
/// Turns a <see cref="CheckReport"/> into text that is safe to paste into an issue. Principles: counts and fixed
/// words only; header values only for an allowlist of names and only when they look like numbers or dates; error text
/// only when it is short, letters and punctuation only (no digits, no markup) and not a secret; everything is passed
/// through <see cref="OutputScrubber"/> at the end. Never prints a key, SteamID, name, title, URL or body.
/// </summary>
public static partial class ReportFormatter
{
    private const string NotShown = "not shown";

    public static string Format(CheckReport report, OutputScrubber scrubber)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(scrubber);

        var sb = new StringBuilder();
        sb.AppendLine("Steam real-account check: structural findings only");
        sb.AppendLine("settings: " + Safe(report.Settings, FreeText));
        sb.AppendLine("api key: " + Safe(report.ApiKeyStatus, FreeText));
        sb.AppendLine("steamid: " + Safe(report.SteamIdStatus, FreeText));

        foreach (var call in report.Calls)
        {
            sb.AppendLine();
            AppendCall(sb, call, scrubber);
        }

        if (report.Burst is { } burst)
        {
            sb.AppendLine();
            AppendBurst(sb, burst);
        }

        sb.AppendLine();
        AppendPasteBack(sb, report, scrubber);

        // Scrub line by line first (cheap clarity), then once more as a whole.
        return scrubber.Scrub(scrubber.Scrub(sb.ToString()));
    }

    private static void AppendCall(StringBuilder sb, CallFinding call, OutputScrubber scrubber)
    {
        sb.AppendLine("== " + Endpoint(call.Endpoint) + (call.Role is null ? string.Empty : " [" + Role(call.Role) + "]"));
        sb.AppendLine("outcome: " + Outcome(call.Outcome));
        sb.AppendLine("elapsed: " + Ms(call.Elapsed));
        sb.AppendLine("http attempts: " + call.Attempts.Count);
        foreach (var attempt in call.Attempts)
        {
            AppendAttempt(sb, attempt, "  ", scrubber);
        }

        foreach (var fact in call.Facts)
        {
            sb.AppendLine("  " + FactLine(fact));
        }
    }

    private static void AppendAttempt(StringBuilder sb, AttemptObservation a, string indent, OutputScrubber scrubber)
    {
        sb.AppendLine($"{indent}HTTP {a.StatusCode.ToString(CultureInfo.InvariantCulture)} ({Ms(a.Elapsed)})");
        var names = a.HeaderNames.Where(n => HeaderName().IsMatch(n)).ToList();
        if (names.Count > 0)
        {
            sb.AppendLine($"{indent}  header names: " + string.Join(", ", names));
        }

        foreach (var header in SafeHeaders(a))
        {
            sb.AppendLine($"{indent}  {header.Name}: {header.Value}");
        }

        if (a.BodyShape is not null)
        {
            sb.AppendLine($"{indent}  body shape: " + Safe(a.BodyShape, Shape));
        }

        if (a.ErrorText is not null)
        {
            sb.AppendLine($"{indent}  error class: " + Classify(a.ErrorText));
            sb.AppendLine($"{indent}  error text: " + ErrorTextOrNotShown(a.ErrorText, scrubber));
        }
    }

    private static void AppendBurst(StringBuilder sb, BurstFinding b)
    {
        sb.AppendLine("== Burst test (GetPlayerAchievements) [" + Role(b.Role) + "]");
        sb.AppendLine($"requested {b.Requested} calls, concurrency {b.Concurrency}, spacing {Ms(b.Spacing)}, max attempts {b.MaxAttempts}");
        sb.AppendLine("elapsed: " + Ms(b.Elapsed));
        sb.AppendLine("call outcomes: " + string.Join(", ", b.Outcomes.OrderBy(o => o.Key, StringComparer.Ordinal).Select(o => Outcome(o.Key) + "=" + o.Value.ToString(CultureInfo.InvariantCulture))));
        sb.AppendLine("http attempts observed: " + b.Attempts.Count);
        sb.AppendLine("status codes: " + StatusCounts(b.Attempts));
        sb.AppendLine("attempt time: " + TimeSummary(b.Attempts));
        var retryAfter = RetryAfterValues(b.Attempts);
        sb.AppendLine("Retry-After values: " + (retryAfter.Count == 0 ? "none" : string.Join(", ", retryAfter)));
        sb.AppendLine("rate-limit headers: " + RateLimitHeaders(b.Attempts));
    }

    private static void AppendPasteBack(StringBuilder sb, CheckReport report, OutputScrubber scrubber)
    {
        sb.AppendLine("PASTE BACK (check once, then paste into the issues named below)");

        sb.AppendLine();
        sb.AppendLine("R1 (#48): hidden achievements and description text");
        var any = false;
        foreach (var call in report.Calls)
        {
            foreach (var fact in call.Facts.Where(f => f.Label.Contains("hidden", StringComparison.OrdinalIgnoreCase)))
            {
                any = true;
                sb.AppendLine($"  [{Role(call.Role ?? "all")}] {Endpoint(call.Endpoint)}: {FactLine(fact)}");
            }
        }

        if (!any)
        {
            sb.AppendLine("  nothing recorded (no --hidden game, or its calls failed)");
        }

        sb.AppendLine();
        sb.AppendLine("R2 (#49) and question (#56): error shape per game");
        var shapes = false;
        foreach (var call in report.Calls.Where(c => c.Endpoint == "GetPlayerAchievements"))
        {
            shapes = true;
            var first = call.Attempts.Count > 0 ? call.Attempts[^1] : null;
            sb.Append($"  [{Role(call.Role ?? "all")}] client outcome {Outcome(call.Outcome)}");
            if (first is not null)
            {
                sb.Append($", HTTP {first.StatusCode.ToString(CultureInfo.InvariantCulture)}, body shape {Safe(first.BodyShape ?? "none", Shape)}");
                if (first.ErrorText is not null)
                {
                    sb.Append($", error class {Classify(first.ErrorText)}, error text {ErrorTextOrNotShown(first.ErrorText, scrubber)}");
                }
            }

            sb.AppendLine();
        }

        if (!shapes)
        {
            sb.AppendLine("  nothing recorded");
        }

        sb.AppendLine();
        sb.AppendLine("R3 (#50): rate limits");
        var all = report.Calls.SelectMany(c => c.Attempts).Concat(report.Burst?.Attempts ?? []).ToList();
        sb.AppendLine("  status codes over all attempts: " + (all.Count == 0 ? "none" : StatusCounts(all)));
        var ra = RetryAfterValues(all);
        sb.AppendLine("  Retry-After values: " + (ra.Count == 0 ? "none" : string.Join(", ", ra)));
        sb.AppendLine("  rate-limit headers: " + RateLimitHeaders(all));
        if (report.Burst is { } b)
        {
            sb.AppendLine($"  burst: requested {b.Requested}, concurrency {b.Concurrency}, spacing {Ms(b.Spacing)}, max attempts {b.MaxAttempts}, elapsed {Ms(b.Elapsed)}, status codes {StatusCounts(b.Attempts)}");
        }
        else
        {
            sb.AppendLine(report.BurstNote is null ? "  burst: not run" : "  burst: not run (" + Safe(report.BurstNote, FreeText) + ")");
        }

        sb.AppendLine();
        sb.AppendLine("This report never prints your key, SteamID, names, avatars, game titles, app ids or response bodies.");
        sb.AppendLine("Still read it once before pasting. If anything looks personal, leave that line out.");
    }

    private static string FactLine(Fact f) => $"{Safe(f.Label, FreeText)} = {Safe(f.Value, FactValue)}";

    private static string Endpoint(string value) => Safe(value, EndpointName, "unknown");

    private static string Role(string value) => Safe(value, RoleName, "app");

    private static string Outcome(string value) => Outcomes.All.Contains(value) ? value : "unclassified";

    private static string Ms(TimeSpan t) => ((long)Math.Round(t.TotalMilliseconds)).ToString(CultureInfo.InvariantCulture) + " ms";

    private static string Safe(string value, Regex allowed, string fallback = "(omitted)") =>
        allowed.IsMatch(value) ? value : fallback;

    private static string StatusCounts(IEnumerable<AttemptObservation> attempts)
    {
        var groups = attempts.GroupBy(a => a.StatusCode).OrderBy(g => g.Key).Select(g => $"{g.Key.ToString(CultureInfo.InvariantCulture)} x {g.Count().ToString(CultureInfo.InvariantCulture)}").ToList();
        return groups.Count == 0 ? "none" : string.Join(", ", groups);
    }

    private static string TimeSummary(IReadOnlyList<AttemptObservation> attempts)
    {
        if (attempts.Count == 0)
        {
            return "none";
        }

        var sorted = attempts.Select(a => a.Elapsed).Order().ToList();
        return $"min {Ms(sorted[0])}, median {Ms(sorted[sorted.Count / 2])}, max {Ms(sorted[^1])}";
    }

    private static List<string> RetryAfterValues(IEnumerable<AttemptObservation> attempts) =>
        [.. attempts.SelectMany(SafeHeaders)
            .Where(h => h.Name.Equals("Retry-After", StringComparison.OrdinalIgnoreCase))
            .Select(h => h.Value)
            .Distinct(StringComparer.Ordinal)];

    private static string RateLimitHeaders(IEnumerable<AttemptObservation> attempts)
    {
        var names = attempts.SelectMany(a => a.HeaderNames)
            .Where(n => HeaderName().IsMatch(n) && RateLimitName().IsMatch(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return names.Count == 0 ? "none observed" : string.Join(", ", names);
    }

    private static IEnumerable<HeaderObservation> SafeHeaders(AttemptObservation a) =>
        a.Headers
            .Where(h => AllowedHeader().IsMatch(h.Name) && AllowedHeaderValue().IsMatch(h.Value) && h.Value.Any(char.IsDigit))
            .Select(h => new HeaderObservation(h.Name, h.Value));

    /// <summary>Fixed vocabulary for the kind of error text. Never contains any of the text.</summary>
    public static string Classify(string text)
    {
        if (text.Contains("no stats", StringComparison.OrdinalIgnoreCase))
        {
            return "no-stats";
        }

        if (text.Contains("not public", StringComparison.OrdinalIgnoreCase) || text.Contains("private", StringComparison.OrdinalIgnoreCase))
        {
            return "private-profile";
        }

        if (text.Contains("not found", StringComparison.OrdinalIgnoreCase) || text.Contains("unknown", StringComparison.OrdinalIgnoreCase))
        {
            return "not-found";
        }

        if (text.Contains("forbidden", StringComparison.OrdinalIgnoreCase) || text.Contains("access denied", StringComparison.OrdinalIgnoreCase) || text.Contains("invalid", StringComparison.OrdinalIgnoreCase))
        {
            return "access";
        }

        return "other";
    }

    private static readonly string[] KnownPhrases = ["Requested app has no stats", "Profile is not public"];

    // Free text is shown only on an exact (case-insensitive, optional final period) match of a known fixed Steam phrase.
    private static string ErrorTextOrNotShown(string text, OutputScrubber scrubber) =>
        IsKnownPhrase(text) && IsSafeErrorText(text) && scrubber.Scrub(text) == text ? "\"" + text + "\"" : NotShown;

    private static bool IsKnownPhrase(string text)
    {
        var t = text.Trim().TrimEnd('.');
        return KnownPhrases.Any(p => p.Equals(t, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Short, letters and basic punctuation only: no digits, markup, URLs or ids. Anything else is not shown.</summary>
    public static bool IsSafeErrorText(string text) => SafeErrorText().IsMatch(text);

    [GeneratedRegex(@"^[A-Za-z][A-Za-z ,.'\-]{0,79}$")]
    private static partial Regex SafeErrorText();

    [GeneratedRegex(@"^[A-Za-z0-9 ,.:;/()_=+\-]{1,100}$")]
    private static partial Regex FreeTextPattern();

    private static Regex FreeText => FreeTextPattern();

    [GeneratedRegex(@"^[A-Za-z0-9 ./:%\-]{1,40}$")]
    private static partial Regex FactValuePattern();

    private static Regex FactValue => FactValuePattern();

    [GeneratedRegex(@"^[A-Za-z]{1,40}$")]
    private static partial Regex EndpointNamePattern();

    private static Regex EndpointName => EndpointNamePattern();

    [GeneratedRegex(@"^[a-z0-9\-]{1,20}$")]
    private static partial Regex RoleNamePattern();

    private static Regex RoleName => RoleNamePattern();

    [GeneratedRegex(@"^[A-Za-z_0-9{}\[\],]{1,200}$")]
    private static partial Regex ShapePattern();

    private static Regex Shape => ShapePattern();

    [GeneratedRegex(@"^[A-Za-z0-9_\-]{1,40}$")]
    private static partial Regex HeaderName();

    [GeneratedRegex(@"^(retry-after|x-ratelimit[\w\-]*|ratelimit[\w\-]*|x-rate-limit[\w\-]*|x-eresult)$", RegexOptions.IgnoreCase)]
    private static partial Regex AllowedHeader();

    [GeneratedRegex(@"rate|retry|limit|quota|eresult", RegexOptions.IgnoreCase)]
    private static partial Regex RateLimitName();

    [GeneratedRegex(@"^[0-9A-Za-z ,;=:./+\-]{1,40}$")]
    private static partial Regex AllowedHeaderValue();
}
