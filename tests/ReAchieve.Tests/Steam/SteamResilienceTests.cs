using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ReAchieve.Core.Steam;
using ReAchieve.Infrastructure.Steam;
using Xunit;

namespace ReAchieve.Tests.Steam;

/// <summary>
/// The HTTP resilience pipeline (SPEC 5.4, R3): retries, Retry-After, concurrency cap, spacing and re-readable
/// options. Real pipeline, fake primary handler, fake time: nothing here sleeps.
/// </summary>
public class SteamResilienceTests
{
    // Built at runtime so no literal ever looks like a real key or SteamID.
    private static readonly string FakeKey = new string('e', 16) + new string('f', 16);
    private static readonly string FakeSteamId = "7656119" + new string('3', 10);

    private const string OwnedGamesJson = """{"response":{"game_count":1,"games":[{"appid":10,"name":"G","playtime_forever":5}]}}""";

    private sealed class CountingHandler(Func<int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(Interlocked.Increment(ref _count)));
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static Task<IReadOnlyList<OwnedGame>> Owned(SteamTestHost host) =>
        host.Client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken);

    [Fact]
    public async Task OwnedGames_500ThenSuccess_IsRetried()
    {
        var handler = new CountingHandler(n => n == 1 ? Json("{}", HttpStatusCode.InternalServerError) : Json(OwnedGamesJson));
        using var host = new SteamTestHost(handler, FakeKey);

        var games = await Owned(host);

        Assert.Single(games);
        Assert.Equal(2, handler.Count);
        Assert.Equal([TimeSpan.FromSeconds(1)], host.Time.Waits);
    }

    [Fact]
    public async Task OwnedGames_RepeatedFailure_GivesUpAfterConfiguredAttempts()
    {
        var handler = new CountingHandler(_ => Json("{}", HttpStatusCode.ServiceUnavailable));
        using var host = new SteamTestHost(handler, FakeKey);

        var ex = await Assert.ThrowsAsync<SteamApiException>(() => Owned(host));

        Assert.Equal(503, ex.StatusCode);
        Assert.Equal(3, handler.Count);
        Assert.DoesNotContain(FakeKey, ex.ToString());
    }

    [Fact]
    public async Task Http429_HonoursRetryAfter_AndCapsIt()
    {
        var handler = new CountingHandler(n =>
        {
            if (n > 2)
            {
                return Json(OwnedGamesJson);
            }

            var r = Json("{}", HttpStatusCode.TooManyRequests);
            r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(n == 1 ? 7 : 100000));
            return r;
        });
        using var host = new SteamTestHost(handler, FakeKey);

        await Owned(host);

        Assert.Equal([TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(60)], host.Time.Waits);
    }

    [Fact]
    public async Task RetryAfterAsDate_IsHonoured()
    {
        var handler = new CountingHandler(n =>
        {
            if (n > 1)
            {
                return Json(OwnedGamesJson);
            }

            var r = Json("{}", HttpStatusCode.TooManyRequests);
            r.Headers.RetryAfter = new RetryConditionHeaderValue(new RecordingTimeProvider().GetUtcNow().AddSeconds(12));
            return r;
        });
        using var host = new SteamTestHost(handler, FakeKey);

        await Owned(host);

        Assert.Equal([TimeSpan.FromSeconds(12)], host.Time.Waits);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Http401And403_AreNeverRetried(HttpStatusCode status)
    {
        var handler = new CountingHandler(_ => Json("{}", status));
        using var host = new SteamTestHost(handler, FakeKey);

        var ex = await Assert.ThrowsAsync<SteamAuthorizationException>(() => Owned(host));

        Assert.Equal((int)status, ex.StatusCode);
        Assert.Equal(1, handler.Count);
        Assert.Empty(host.Time.Waits);
    }

    [Fact]
    public async Task OtherClientErrors_AreNotRetried()
    {
        var handler = new CountingHandler(_ => Json("{}", HttpStatusCode.BadRequest));
        using var host = new SteamTestHost(handler, FakeKey);

        await Assert.ThrowsAsync<SteamApiException>(() => Owned(host));

        Assert.Equal(1, handler.Count);
    }

    [Fact]
    public async Task TransientNetworkError_IsRetried_AndNeverLeaksKey()
    {
        var handler = new CountingHandler(n => n == 1 ? throw new HttpRequestException("boom " + FakeKey) : Json(OwnedGamesJson));
        using var host = new SteamTestHost(handler, FakeKey);

        Assert.Single(await Owned(host));
        Assert.Equal(2, handler.Count);

        var failing = new CountingHandler(_ => throw new HttpRequestException("boom " + FakeKey));
        using var host2 = new SteamTestHost(failing, FakeKey);
        var ex = await Assert.ThrowsAsync<SteamApiException>(() => Owned(host2));
        Assert.Equal(3, failing.Count);
        Assert.DoesNotContain(FakeKey, ex.ToString());
    }

    [Fact]
    public async Task RetryCountAndBackoffBase_AreConfigurable()
    {
        var handler = new CountingHandler(_ => Json("{}", HttpStatusCode.InternalServerError));
        var options = new SteamResilienceOptions { MaxAttempts = 5, BaseDelay = TimeSpan.FromSeconds(3), RequestSpacing = TimeSpan.Zero };
        using var host = new SteamTestHost(handler, FakeKey, options);

        await Assert.ThrowsAsync<SteamApiException>(() => Owned(host));

        Assert.Equal(5, handler.Count);
        Assert.Equal([3, 6, 12, 24], host.Time.Waits.Select(w => (int)w.TotalSeconds));
    }

    [Fact]
    public async Task SingleAttempt_MeansNoRetry()
    {
        var handler = new CountingHandler(_ => Json("{}", HttpStatusCode.InternalServerError));
        using var host = new SteamTestHost(handler, FakeKey, new SteamResilienceOptions { MaxAttempts = 1, RequestSpacing = TimeSpan.Zero });

        await Assert.ThrowsAsync<SteamApiException>(() => Owned(host));

        Assert.Equal(1, handler.Count);
    }

    [Fact]
    public async Task ChangedOptions_AreReadAgainWithoutRestart()
    {
        var handler = new CountingHandler(_ => Json("{}", HttpStatusCode.InternalServerError));
        using var host = new SteamTestHost(handler, FakeKey);

        await Assert.ThrowsAsync<SteamApiException>(() => Owned(host));
        Assert.Equal(3, handler.Count);

        host.Options.Set(new SteamResilienceOptions { MaxAttempts = 2, RequestSpacing = TimeSpan.Zero });

        await Assert.ThrowsAsync<SteamApiException>(() => Owned(host));
        Assert.Equal(5, handler.Count);
    }

    [Fact]
    public async Task RequestSpacing_WaitsAfterEachRequest_AndIsConfigurable()
    {
        var handler = new CountingHandler(_ => Json(OwnedGamesJson));
        var options = new SteamResilienceOptions { RequestSpacing = TimeSpan.FromMilliseconds(250) };
        using var host = new SteamTestHost(handler, FakeKey, options);

        await Owned(host);
        await Owned(host);

        Assert.Equal([TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(250)], host.Time.Waits);
    }

    [Fact]
    public async Task Concurrency_NeverExceedsTheLimit_AndReachesIt()
    {
        const int limit = 3;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = 0;
        var max = 0;
        var handler = new GateHandler(async () =>
        {
            var now = Interlocked.Increment(ref current);
            InterlockedMax(ref max, now);
            if (now == limit)
            {
                reached.TrySetResult();
            }

            await release.Task;
            Interlocked.Decrement(ref current);
        }, () => Json(OwnedGamesJson));
        using var host = new SteamTestHost(handler, FakeKey, new SteamResilienceOptions { MaxConcurrency = limit, RequestSpacing = TimeSpan.Zero });

        var calls = Enumerable.Range(0, 10).Select(_ => Task.Run(() => Owned(host), TestContext.Current.CancellationToken)).ToList();
        await reached.Task.WaitAsync(TestContext.Current.CancellationToken);
        release.SetResult();
        await Task.WhenAll(calls);

        Assert.Equal(limit, Volatile.Read(ref max));
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        do
        {
            seen = Volatile.Read(ref target);
        }
        while (value > seen && Interlocked.CompareExchange(ref target, value, seen) != seen);
    }

    private sealed class GateHandler(Func<Task> gate, Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await gate();
            return respond();
        }
    }
}
