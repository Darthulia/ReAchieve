using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using ReAchieve.RealAccountCheck;
using Xunit;

namespace ReAchieve.Tests.RealAccountCheck;

/// <summary>
/// Whole tool run against a fake HTTP handler: real DI, real client, real resilience pipeline, real observer, real
/// formatter. The fake responses carry personal-looking data that must never appear in the output.
/// </summary>
public class CheckRunnerTests
{
    private static readonly string FakeKey = new string('1', 16) + new string('a', 16);
    private static readonly string FakeSteamId = "7656119" + new string('4', 10);
    private const string PersonalName = "Zebulon Quixote";
    private const string GameTitle = "Secret Library Title";

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Requests);
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        JsonRaw(status, body.Replace("@@ID@@", FakeSteamId).Replace("@@NAME@@", PersonalName).Replace("@@TITLE@@", GameTitle));

    private static HttpResponseMessage JsonRaw(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static string Query(HttpRequestMessage r, string name) =>
        System.Web.HttpUtility.ParseQueryString(r.RequestUri!.Query)[name] ?? string.Empty;

    private static HttpResponseMessage Respond(HttpRequestMessage r)
    {
        var path = r.RequestUri!.AbsolutePath;
        var app = Query(r, "appid");
        if (path.Contains("GetOwnedGames"))
        {
            return Json(HttpStatusCode.OK, """{"response":{"game_count":2,"games":[{"appid":10,"name":"@@TITLE@@","playtime_forever":5},{"appid":20,"name":"Other","playtime_forever":0}]}}""");
        }

        if (path.Contains("GetPlayerSummaries"))
        {
            return Json(HttpStatusCode.OK, """{"response":{"players":[{"steamid":"@@ID@@","personaname":"@@NAME@@","avatarfull":"https://example.invalid/a.jpg"}]}}""");
        }

        if (path.Contains("GetSchemaForGame"))
        {
            return Json(HttpStatusCode.OK, """
                {"game":{"availableGameStats":{"achievements":[
                {"name":"A","displayName":"One","hidden":0,"description":"Visible text","icon":"https://example.invalid/i.jpg","icongray":"https://example.invalid/g.jpg"},
                {"name":"B","displayName":"Two","hidden":1,"description":"Hidden but described","icon":"https://example.invalid/i.jpg","icongray":"https://example.invalid/g.jpg"},
                {"name":"C","displayName":"Three","hidden":1,"icon":"https://example.invalid/i.jpg","icongray":"https://example.invalid/g.jpg"}]}}}
                """);
        }

        if (path.Contains("GetGlobalAchievementPercentagesForApp"))
        {
            return Json(HttpStatusCode.OK, """{"achievementpercentages":{"achievements":[{"name":"A","percent":50.5},{"name":"B","percent":1.5}]}}""");
        }

        if (path.Contains("GetPlayerAchievements"))
        {
            if (app == "20")
            {
                return Json(HttpStatusCode.BadRequest, """{"playerstats":{"error":"Requested app has no stats","success":false}}""");
            }

            if (app == "30")
            {
                var throttled = Json(HttpStatusCode.TooManyRequests, "{}");
                throttled.Headers.TryAddWithoutValidation("Retry-After", "7");
                return throttled;
            }

            return Json(HttpStatusCode.OK, """{"playerstats":{"steamID":"@@ID@@","gameName":"@@TITLE@@","success":true,"achievements":[{"apiname":"A","achieved":1,"unlocktime":1700000000,"name":"One","description":"Visible text"},{"apiname":"B","achieved":0,"unlocktime":0,"name":"Two","description":"Hidden but described"},{"apiname":"C","achieved":0,"unlocktime":0}]}}""");
        }

        return Json(HttpStatusCode.NotFound, "{}");
    }

    private static async Task<string> RunAsync(string[] args, Func<HttpRequestMessage, HttpResponseMessage>? respond = null, string? key = null)
    {
        var options = CheckOptions.Parse(args).Options!;
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Steam:ApiKey"] = key ?? FakeKey, ["Steam:SteamId"] = FakeSteamId })
            .Build();
        var handler = new FakeHandler(respond ?? Respond);
        await using var host = CheckHost.Build(config, options, handler);

        var report = await host.RunAsync(CancellationToken.None);
        return ReportFormatter.Format(report, host.Scrubber);
    }

    [Fact]
    public async Task Full_run_reports_structure_and_leaks_nothing_personal()
    {
        var output = await RunAsync(["--hidden", "10", "--none", "20", "--burst", "3", "--spacing-ms", "0", "--attempts", "1"]);

        Assert.DoesNotContain(FakeKey, output);
        Assert.DoesNotContain(FakeSteamId, output);
        Assert.DoesNotContain(PersonalName, output);
        Assert.DoesNotContain(GameTitle, output);
        Assert.DoesNotContain("example.invalid", output);

        // R1: two hidden, one of them with text, in both the schema and the player response.
        Assert.Contains(FactLabels.SchemaHidden + " = 2", output);
        Assert.Contains(FactLabels.SchemaHiddenWithText + " = 1", output);
        Assert.Contains(FactLabels.PlayerHiddenWithText + " = 1", output);
        // R2 / #56: the no-stats shape.
        Assert.Contains("HTTP 400", output);
        Assert.Contains("playerstats{error,success}", output);
        Assert.Contains("error class: no-stats", output);
        Assert.Contains("\"Requested app has no stats\"", output);
        // Owned games: count only.
        Assert.Contains(FactLabels.OwnedGames + " = 2", output);
        // Burst.
        Assert.Contains("requested 3", output);
    }

    [Fact]
    public async Task Observed_429_and_Retry_After_are_reported_without_the_app_being_named()
    {
        var output = await RunAsync(["--normal", "30", "--burst", "0", "--spacing-ms", "0", "--attempts", "1"]);

        Assert.Contains("429", output);
        Assert.Contains("Retry-After: 7", output);
        Assert.DoesNotContain(FakeKey, output);
        Assert.DoesNotContain(FakeSteamId, output);
    }

    [Fact]
    public async Task The_observer_leaves_the_response_body_readable_for_the_client()
    {
        // The full run above only succeeds with a parsed achievement list if the buffered body reached the client.
        var output = await RunAsync(["--normal", "10", "--burst", "0", "--spacing-ms", "0", "--attempts", "1"]);

        Assert.Contains(FactLabels.PlayerAchievements + " = 3", output);
        Assert.Contains(FactLabels.PlayerUnlocked + " = 1", output);
    }

    [Fact]
    public async Task Burst_sends_the_requested_number_of_requests_to_the_chosen_game_only()
    {
        var handler = new FakeHandler(Respond);
        var options = CheckOptions.Parse(["--hidden", "10", "--normal", "11", "--burst", "6", "--spacing-ms", "0", "--attempts", "1"]).Options!;
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Steam:ApiKey"] = FakeKey, ["Steam:SteamId"] = FakeSteamId })
            .Build();
        await using var host = CheckHost.Build(config, options, handler);

        var report = await host.RunAsync(CancellationToken.None);

        Assert.Equal(6, report.Burst!.Requested);
        Assert.Equal("normal", report.Burst.Role);
        Assert.Equal(6, report.Burst.Attempts.Count);
    }

    [Fact]
    public async Task A_run_with_only_a_none_game_skips_the_burst_and_says_why()
    {
        var output = await RunAsync(["--none", "20", "--burst", "5", "--spacing-ms", "0", "--attempts", "1"]);

        Assert.DoesNotContain("== Burst test", output);
        Assert.Contains("burst: not run (burst skipped", output);
        Assert.Contains("--normal", output);
    }

    [Fact]
    public async Task Missing_credentials_stop_the_run_without_any_request()
    {
        var handler = new FakeHandler(Respond);
        var options = CheckOptions.Parse(["--normal", "10"]).Options!;
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        await using var host = CheckHost.Build(config, options, handler);

        var report = await host.RunAsync(CancellationToken.None);

        Assert.Equal("not set", report.ApiKeyStatus);
        Assert.Empty(report.Calls);
        Assert.Equal(0, handler.Requests);
    }
}
