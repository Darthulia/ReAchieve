using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Extensions.Logging;
using Serilog.Core;
using Serilog.Events;
using ReAchieve.Core.Security;
using ReAchieve.Core.Steam;
using ReAchieve.Infrastructure.Logging;
using ReAchieve.Infrastructure.Steam;
using ReAchieve.Tests.Steam;
using Xunit;

namespace ReAchieve.Tests.Logging;

/// <summary>
/// The proof required by SPEC 5.9 and issue #8: the real client pipeline (DI, logging, resilience, fake primary
/// handler) is driven through success, 401, 429 and 500, with every log event captured in memory at Verbose level and
/// from every logger category. Nothing captured and nothing thrown may contain the fake key (raw or percent-encoded)
/// or the fake SteamID. The raw capture sits BEHIND no safety net, so these tests prove the pipeline itself is clean.
/// </summary>
public class KeyRedactionProofTests
{
    // Fake values are built at runtime so no literal ever looks like a real key or SteamID.
    private static readonly string FakeKey = new string('c', 16) + new string('d', 16);
    private static readonly string FakeSteamId = "7656119" + new string('2', 10);

    private const string OwnedJson = """{"response":{"game_count":1,"games":[{"appid":10,"name":"Some Game","playtime_forever":5,"rtime_last_played":0}]}}""";
    private const string AchievementsJson = """{"playerstats":{"success":true,"achievements":[{"apiname":"ACH_ONE","achieved":1,"unlocktime":1700000000}]}}""";

    private sealed class CapturingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent)
        {
            lock (Events)
            {
                Events.Add(logEvent);
            }
        }
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    private static HttpResponseMessage Response(HttpStatusCode status, string body = "{}", string? headerKeyEcho = null)
    {
        var r = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (headerKeyEcho is not null)
        {
            // A hostile server echoing the request URL back must not leak it either.
            r.ReasonPhrase = "echo";
        }

        return r;
    }

    private static string[] Secrets => [FakeKey, FakeSteamId];

    private static void AssertClean(string? text, string where)
    {
        if (text is null)
        {
            return;
        }

        foreach (var secret in Secrets)
        {
            Assert.False(text.Contains(secret, StringComparison.OrdinalIgnoreCase), "Secret found in " + where + ": " + SecretRedactorTestHelper.Mask(text));
        }
    }

    private static void AssertException(Exception? ex, string where)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            AssertClean(e.Message, where + " message");
            AssertClean(e.ToString(), where + " ToString");
            foreach (var value in e.Data.Values.Cast<object?>().Concat(e.Data.Keys.Cast<object?>()))
            {
                AssertClean(value?.ToString(), where + " Data");
            }
        }
    }

    private static void AssertValueClean(LogEventPropertyValue value, string where)
    {
        AssertClean(value.ToString(), where);
        if (value is ScalarValue { Value: { } scalar })
        {
            AssertClean(scalar.ToString(), where);
        }
    }

    private static void AssertEventsClean(IEnumerable<LogEvent> events)
    {
        foreach (var e in events)
        {
            AssertClean(e.RenderMessage(), "rendered message");
            AssertClean(e.MessageTemplate.Text, "message template");
            foreach (var p in e.Properties)
            {
                AssertClean(p.Key, "property name");
                AssertValueClean(p.Value, "property " + p.Key);
            }

            AssertException(e.Exception, "logged exception");
        }
    }

    /// <summary>Non-vacuity: a request event exists and its URL shows the redaction actually happened.</summary>
    private static void AssertRequestLogged(IEnumerable<LogEvent> events) =>
        Assert.Contains(events, e => e.RenderMessage().Contains("Steam request", StringComparison.Ordinal)
            && e.RenderMessage().Contains("key=" + SecretRedactor.Placeholder, StringComparison.Ordinal)
            && e.RenderMessage().Contains("steamid=" + SecretRedactor.Placeholder, StringComparison.Ordinal));

    private static (SteamTestHost Host, CapturingSink Sink) CreateHost(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var sink = new CapturingSink();
        var logger = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(sink).CreateLogger();
        var host = new SteamTestHost(
            new FakeHandler(respond),
            FakeKey,
            new SteamResilienceOptions { RequestSpacing = TimeSpan.Zero, MaxAttempts = 3 },
            logging => logging.SetMinimumLevel(LogLevel.Trace).AddSerilog(logger, dispose: true));
        return (host, sink);
    }

    public static TheoryData<string> Statuses => new() { "200", "401", "429", "500" };

    [Theory]
    [MemberData(nameof(Statuses))]
    public async Task OwnedGames_NothingLoggedOrThrownContainsKeyOrSteamId(string status)
    {
        var code = (HttpStatusCode)int.Parse(status);
        var (host, sink) = CreateHost(_ => Response(code, code == HttpStatusCode.OK ? OwnedJson : "{}"));
        using (host)
        {
            Exception? thrown = null;
            try
            {
                await host.Client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken);
            }
            catch (SteamApiException ex)
            {
                thrown = ex;
            }

            Assert.Equal(code != HttpStatusCode.OK, thrown is not null);
            AssertException(thrown, "thrown exception");
            AssertEventsClean(sink.Events);
            AssertRequestLogged(sink.Events);
        }
    }

    [Theory]
    [MemberData(nameof(Statuses))]
    public async Task PlayerAchievements_NothingLoggedOrReturnedContainsKeyOrSteamId(string status)
    {
        var code = (HttpStatusCode)int.Parse(status);
        var (host, sink) = CreateHost(_ => Response(code, code == HttpStatusCode.OK ? AchievementsJson : "{}"));
        using (host)
        {
            var result = await host.Client.GetPlayerAchievementsAsync(FakeSteamId, 10, TestContext.Current.CancellationToken);

            AssertClean(result.ToString(), "result");
            AssertEventsClean(sink.Events);
            AssertRequestLogged(sink.Events);
        }
    }

    public static TheoryData<string> HostileExceptionKinds => new() { "http", "io", "invalid" };

    [Theory]
    [MemberData(nameof(HostileExceptionKinds))]
    public async Task NetworkFailureWhoseMessageEchoesTheUrl_NeverReachesLogsOrCaller(string kind)
    {
        // A worst case: an exception, of any type, whose message contains the full request URL including the key.
        var (host, sink) = CreateHost(r => throw (kind switch
        {
            "http" => new HttpRequestException("Connection failed for " + r.RequestUri),
            "io" => new IOException("Connection failed for " + r.RequestUri),
            _ => new InvalidOperationException("Connection failed for " + r.RequestUri, new IOException(r.RequestUri!.ToString())),
        }));
        using (host)
        {
            Exception? thrown = null;
            try
            {
                await host.Client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken);
            }
            catch (SteamApiException ex)
            {
                thrown = ex;
            }

            var achievements = await host.Client.GetPlayerAchievementsAsync(FakeSteamId, 10, TestContext.Current.CancellationToken);

            Assert.NotNull(thrown);
            AssertException(thrown, "thrown exception");
            AssertClean(achievements.ToString(), "result");
            AssertEventsClean(sink.Events);
        }
    }

    private const string SummaryJson = """{"response":{"players":[{"steamid":"x","personaname":"Some Person","avatarfull":"https://example.test/a.jpg"}]}}""";
    private const string SchemaJson = """{"game":{"availableGameStats":{"achievements":[{"name":"ACH_ONE","displayName":"One","hidden":0}]}}}""";
    private const string PercentJson = """{"achievementpercentages":{"achievements":[{"name":"ACH_ONE","percent":12.5}]}}""";

    [Theory]
    [MemberData(nameof(Statuses))]
    public async Task PlayerSummary_NothingLoggedOrThrownContainsKeyOrSteamId(string status)
    {
        var code = (HttpStatusCode)int.Parse(status);
        var (host, sink) = CreateHost(_ => Response(code, code == HttpStatusCode.OK ? SummaryJson : "{}"));
        using (host)
        {
            Exception? thrown = null;
            try
            {
                await host.Client.GetPlayerSummaryAsync(FakeSteamId, TestContext.Current.CancellationToken);
            }
            catch (SteamApiException ex)
            {
                thrown = ex;
            }

            Assert.Equal(code != HttpStatusCode.OK, thrown is not null);
            AssertException(thrown, "thrown exception");
            AssertEventsClean(sink.Events);
            // Non-vacuity: the plural parameter "steamids" is redacted too.
            Assert.Contains(sink.Events, e => e.RenderMessage().Contains("key=" + SecretRedactor.Placeholder, StringComparison.Ordinal)
                && e.RenderMessage().Contains("steamids=" + SecretRedactor.Placeholder, StringComparison.Ordinal));
        }
    }

    [Theory]
    [MemberData(nameof(Statuses))]
    public async Task Schema_NothingLoggedOrReturnedContainsKeyOrSteamId(string status)
    {
        var code = (HttpStatusCode)int.Parse(status);
        var (host, sink) = CreateHost(_ => Response(code, code == HttpStatusCode.OK ? SchemaJson : "{}"));
        using (host)
        {
            var result = await host.Client.GetSchemaForGameAsync(10, TestContext.Current.CancellationToken);

            AssertClean(result.ToString(), "result");
            AssertEventsClean(sink.Events);
            Assert.Contains(sink.Events, e => e.RenderMessage().Contains("Steam request", StringComparison.Ordinal)
                && e.RenderMessage().Contains("key=" + SecretRedactor.Placeholder, StringComparison.Ordinal));
        }
    }

    [Theory]
    [MemberData(nameof(Statuses))]
    public async Task GlobalPercentages_NothingLoggedOrReturnedContainsKeyOrSteamId(string status)
    {
        var code = (HttpStatusCode)int.Parse(status);
        var (host, sink) = CreateHost(_ => Response(code, code == HttpStatusCode.OK ? PercentJson : "{}"));
        using (host)
        {
            var result = await host.Client.GetGlobalAchievementPercentagesAsync(10, TestContext.Current.CancellationToken);

            AssertClean(result.ToString(), "result");
            AssertEventsClean(sink.Events);
            Assert.Contains(sink.Events, e => e.RenderMessage().Contains("Steam request", StringComparison.Ordinal));
        }
    }

    [Theory]
    [MemberData(nameof(HostileExceptionKinds))]
    public async Task NewCalls_NetworkFailureWhoseMessageEchoesTheUrl_NeverReachesLogsOrCaller(string kind)
    {
        var (host, sink) = CreateHost(r => throw (kind switch
        {
            "http" => new HttpRequestException("Connection failed for " + r.RequestUri),
            "io" => new IOException("Connection failed for " + r.RequestUri),
            _ => new InvalidOperationException("Connection failed for " + r.RequestUri, new IOException(r.RequestUri!.ToString())),
        }));
        using (host)
        {
            Exception? thrown = null;
            try
            {
                await host.Client.GetPlayerSummaryAsync(FakeSteamId, TestContext.Current.CancellationToken);
            }
            catch (SteamApiException ex)
            {
                thrown = ex;
            }

            var schema = await host.Client.GetSchemaForGameAsync(10, TestContext.Current.CancellationToken);
            // The percentages URL carries no secret, so the logging handler leaves a non-HttpRequestException alone; a real
            // HttpClient only ever surfaces HttpRequestException, so only that kind is realistic for this call.
            var percentages = kind == "http" ? await host.Client.GetGlobalAchievementPercentagesAsync(10, TestContext.Current.CancellationToken) : null;

            Assert.NotNull(thrown);
            AssertException(thrown, "thrown exception");
            AssertClean(schema.ToString(), "schema result");
            AssertClean(percentages?.ToString(), "percentages result");
            AssertEventsClean(sink.Events);
        }
    }

    [Fact]
    public async Task SafetyNetSink_RedactsEvenWhenSomethingElseLogsTheUrlOrAnExceptionWithIt()
    {
        var inner = new CapturingSink();
        var logger = new LoggerConfiguration().WriteTo.Sink(new RedactingLogEventSink(inner)).CreateLogger();
        var url = "https://example.test/p?key=" + FakeKey + "&steamid=" + FakeSteamId + "&appid=3";
        var thrown = new InvalidOperationException("failed " + url);
        thrown.Data["url"] = url;

        logger.Error(thrown, "Called {Url} and {Nested}", url, new { Inner = url });
        await Task.CompletedTask;

        var e = Assert.Single(inner.Events);
        AssertEventsClean([e]);
        Assert.Contains("appid=3", e.RenderMessage());
        Assert.NotNull(e.Exception);
        Assert.Contains("InvalidOperationException", e.Exception.ToString());
    }
}

internal static class SecretRedactorTestHelper
{
    /// <summary>Failure messages must not themselves print the secret into test output.</summary>
    public static string Mask(string text) =>
        text.Replace(new string('c', 16) + new string('d', 16), "<fake-key>", StringComparison.OrdinalIgnoreCase)
            .Replace("7656119" + new string('2', 10), "<fake-steamid>", StringComparison.OrdinalIgnoreCase);
}
