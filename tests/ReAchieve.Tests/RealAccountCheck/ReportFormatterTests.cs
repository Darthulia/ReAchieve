using System.Net;
using System.Text;
using ReAchieve.RealAccountCheck;
using Xunit;

namespace ReAchieve.Tests.RealAccountCheck;

/// <summary>
/// Proof for issue #10: whatever the tool observed, its printed output never contains the key or the SteamID (raw or
/// encoded), no header values outside an allowlist, and error text only when it is clearly non-personal.
/// Fake values are built at runtime.
/// </summary>
public class ReportFormatterTests
{
    private static readonly string FakeKey = new string('a', 16) + new string('b', 16);
    private static readonly string FakeSteamId = "7656119" + new string('3', 10);

    private static OutputScrubber Scrubber() => new([FakeKey, FakeSteamId]);

    private static string Format(CheckReport report) => ReportFormatter.Format(report, Scrubber());

    private static AttemptObservation Attempt(
        string endpoint = "GetPlayerAchievements",
        int status = 200,
        string[]? headerNames = null,
        HeaderObservation[]? headers = null,
        string? shape = null,
        string? error = null) =>
        new(endpoint, status, TimeSpan.FromMilliseconds(120), headerNames ?? [], headers ?? [], shape, error);

    private static CheckReport Report(IEnumerable<CallFinding>? calls = null, BurstFinding? burst = null) =>
        new("concurrency 4, spacing 250 ms, attempts 3", "valid format", "valid format", (calls ?? []).ToList(), burst);

    private static CallFinding Call(string endpoint, string? role, string outcome, AttemptObservation[]? attempts = null, Fact[]? facts = null) =>
        new(endpoint, role, outcome, TimeSpan.FromMilliseconds(150), attempts ?? [Attempt(endpoint)], facts ?? []);

    private static void AssertNoSecrets(string text)
    {
        foreach (var secret in new[] { FakeKey, FakeSteamId })
        {
            var variants = new[]
            {
                secret,
                secret.ToUpperInvariant(),
                Uri.EscapeDataString(secret),
                WebUtility.HtmlEncode(secret),
                Convert.ToBase64String(Encoding.UTF8.GetBytes(secret)),
                Convert.ToHexString(Encoding.UTF8.GetBytes(secret)),
            };
            foreach (var v in variants)
            {
                Assert.DoesNotContain(v, text, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void Secrets_in_every_free_text_field_never_reach_the_output()
    {
        var url = $"https://example.invalid/x?key={FakeKey}&steamid={FakeSteamId}";
        var attempt = Attempt(
            status: 400,
            headerNames: [$"x-{FakeKey}"],
            headers: [new HeaderObservation("Retry-After", FakeKey), new HeaderObservation("X-RateLimit-Remaining", FakeSteamId)],
            shape: $"playerstats{{{FakeKey}}}",
            error: $"{url} {Convert.ToBase64String(Encoding.UTF8.GetBytes(FakeKey))} {Uri.EscapeDataString(FakeSteamId)}");
        var report = Report(
            [Call("GetPlayerAchievements", $"role-{FakeKey}", $"outcome-{FakeSteamId}", [attempt], [new Fact($"label {FakeKey}", FakeSteamId)])],
            new BurstFinding("normal", 5, 4, TimeSpan.Zero, 3, TimeSpan.FromSeconds(1), [attempt], new Dictionary<string, int> { [FakeKey] = 1 }));

        var text = Format(report);

        AssertNoSecrets(text);
    }

    [Fact]
    public void Generic_key_and_steamid_shapes_are_removed_even_when_unknown_to_the_scrubber()
    {
        var otherKey = new string('e', 32);
        var otherId = "7656119" + new string('9', 10);
        var report = Report([Call("GetOwnedGames", null, "ok", facts: [new Fact("note", otherKey + " " + otherId)])]);

        var text = Format(report);

        Assert.DoesNotContain(otherKey, text);
        Assert.DoesNotContain(otherId, text);
    }

    [Theory]
    [InlineData("Requested app has no stats", "no-stats", true)]
    [InlineData("requested APP has no stats.", "no-stats", true)]
    [InlineData("Profile is not public", "private-profile", true)]
    [InlineData("Something unexpected happened", "other", false)]
    [InlineData("Sorry Someone", "other", false)]
    [InlineData("Private Someone", "private-profile", false)]
    [InlineData("Someone has no stats", "no-stats", false)]
    [InlineData("Game 12345 owned by Some Player", "other", false)]
    [InlineData("Hello <script>alert(1)</script>", "other", false)]
    public void Error_text_is_classified_and_shown_only_when_clearly_non_personal(string text, string classification, bool shown)
    {
        var report = Report([Call("GetPlayerAchievements", "none", "failed", [Attempt(status: 400, error: text)])]);

        var output = Format(report);

        Assert.Contains("error class: " + classification, output);
        if (shown)
        {
            Assert.Contains("\"" + text + "\"", output);
        }
        else
        {
            Assert.DoesNotContain(text, output);
            Assert.Contains("error text: not shown", output);
        }
    }

    [Fact]
    public void Error_text_of_class_other_is_not_shown_in_the_paste_back_section_either()
    {
        var report = Report([Call("GetPlayerAchievements", "none", "failed", [Attempt(status: 400, error: "Sorry Someone")])]);

        var output = Format(report);

        Assert.DoesNotContain("Sorry Someone", output);
        Assert.Contains("error class other, error text not shown", output);
    }

    [Fact]
    public void A_skipped_burst_is_explained_in_the_report()
    {
        var report = Report() with { BurstNote = "burst skipped: give --normal or --hidden" };

        var output = Format(report);

        Assert.Contains("burst: not run (burst skipped: give --normal or --hidden)", output);
    }

    [Fact]
    public void Error_text_containing_a_secret_is_not_shown_even_if_it_looks_harmless()
    {
        // Only letters, so it passes the shape check, but it is the (fake) key.
        var lettersOnlyKey = new string('q', 32);
        var scrubber = new OutputScrubber([lettersOnlyKey]);
        var report = Report([Call("GetPlayerAchievements", "none", "failed", [Attempt(status: 400, error: "Bad " + lettersOnlyKey)])]);

        var output = ReportFormatter.Format(report, scrubber);

        Assert.DoesNotContain(lettersOnlyKey, output);
        Assert.Contains("error text: not shown", output);
    }

    [Fact]
    public void Header_values_are_printed_only_for_allowlisted_names_but_all_names_are_listed()
    {
        var attempt = Attempt(
            status: 429,
            headerNames: ["Retry-After", "Set-Cookie", "X-Custom"],
            headers:
            [
                new HeaderObservation("Retry-After", "30"),
                new HeaderObservation("Set-Cookie", "session=abc"),
                new HeaderObservation("X-RateLimit-Remaining", "12"),
                new HeaderObservation("X-eresult", "42"),
            ]);

        var output = Format(Report([Call("GetPlayerAchievements", "normal", "failed", [attempt])]));

        Assert.Contains("Retry-After: 30", output);
        Assert.Contains("X-RateLimit-Remaining: 12", output);
        Assert.Contains("X-eresult: 42", output);
        Assert.DoesNotContain("session=abc", output);
        Assert.Contains("Set-Cookie", output);
        Assert.Contains("X-Custom", output);
    }

    [Fact]
    public void Header_values_with_odd_characters_are_not_printed_even_for_allowlisted_names()
    {
        var attempt = Attempt(status: 429, headers: [new HeaderObservation("Retry-After", "30 <b>name</b> Some Player")]);

        var output = Format(Report([Call("GetPlayerAchievements", "normal", "failed", [attempt])]));

        Assert.DoesNotContain("Some Player", output);
    }

    [Fact]
    public void Unknown_outcome_words_and_unsafe_fact_values_are_replaced()
    {
        var report = Report([Call("GetSchemaForGame", "hidden", "My Library Game Title", facts: [new Fact("title", "Half-Life <3>")])]);

        var output = Format(report);

        Assert.DoesNotContain("My Library Game Title", output);
        Assert.DoesNotContain("Half-Life", output);
        Assert.Contains("unclassified", output);
    }

    [Fact]
    public void Hidden_description_counts_appear_in_the_paste_back_section_for_R1()
    {
        var report = Report([Call("GetSchemaForGame", "hidden", "ok", facts:
        [
            new Fact(FactLabels.SchemaHidden, "7"),
            new Fact(FactLabels.SchemaHiddenWithText, "0"),
        ])]);

        var output = Format(report);
        var paste = output[output.IndexOf("PASTE BACK", StringComparison.Ordinal)..];

        Assert.Contains("R1 (#48)", paste);
        Assert.Contains(FactLabels.SchemaHidden + " = 7", paste);
        Assert.Contains(FactLabels.SchemaHiddenWithText + " = 0", paste);
    }

    [Fact]
    public void No_stats_shape_appears_in_the_paste_back_section_for_R2_and_the_open_question()
    {
        var attempt = Attempt(status: 400, shape: "playerstats{error,success}", error: "Requested app has no stats");
        var report = Report([Call("GetPlayerAchievements", "none", "failed", [attempt])]);

        var output = Format(report);
        var paste = output[output.IndexOf("PASTE BACK", StringComparison.Ordinal)..];

        Assert.Contains("R2 (#49) and question (#56)", paste);
        Assert.Contains("HTTP 400", paste);
        Assert.Contains("playerstats{error,success}", paste);
        Assert.Contains("no-stats", paste);
    }

    [Fact]
    public void Rate_limit_findings_appear_in_the_paste_back_section_for_R3()
    {
        var throttled = Attempt(status: 429, headers: [new HeaderObservation("Retry-After", "30")], headerNames: ["Retry-After"]);
        var ok = Attempt(status: 200);
        var burst = new BurstFinding(
            "normal", 20, 4, TimeSpan.FromMilliseconds(250), 3, TimeSpan.FromSeconds(5), [ok, ok, throttled],
            new Dictionary<string, int> { ["achievements"] = 19, ["failed"] = 1 });

        var output = Format(Report(burst: burst));
        var paste = output[output.IndexOf("PASTE BACK", StringComparison.Ordinal)..];

        Assert.Contains("R3 (#50)", paste);
        Assert.Contains("429", paste);
        Assert.Contains("Retry-After", paste);
        Assert.Contains("requested 20", paste);
    }

    [Fact]
    public void Output_ends_with_a_reminder_to_check_before_pasting()
    {
        var output = Format(Report());

        Assert.Contains("PASTE BACK", output);
        Assert.Contains("never prints", output);
    }
}
