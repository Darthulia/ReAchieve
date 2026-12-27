using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ReAchieve.Core.Configuration;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Steam;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Infrastructure.Refresh;
using ReAchieve.Infrastructure.Steam;
using ReAchieve.Tests.Steam;
using Xunit;

namespace ReAchieve.Tests.Refresh;

/// <summary>Wiring of the refresh engine, and the saved settings reaching the real Steam client (#21).</summary>
public sealed class RefreshEngineRegistrationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void TheEngineAndItsSharedStateResolve()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ISteamCredentialResolver>(new FakeResolver(null));
        services.AddSteamApiClient();
        services.AddAppDatabase(Path.Combine(Path.GetTempPath(), "never-created"));
        services.AddAppSettings(new ConfigurationBuilder().Build());
        services.AddRefreshEngine();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        Assert.NotNull(provider.GetRequiredService<IRefreshService>());
        Assert.NotNull(provider.GetRequiredService<IDailyRefreshJob>());
        Assert.NotNull(provider.GetRequiredService<ConfiguredProfileSetup>());
        Assert.Same(provider.GetRequiredService<RefreshCoordinator>(), provider.GetRequiredService<RefreshCoordinator>());
        Assert.Same(
            provider.GetRequiredService<RefreshProgressService>(), provider.GetRequiredService<RefreshProgressService>());
    }

    [Fact]
    public async Task SavedRetrySettingsApplyToTheNextRequest()
    {
        var calls = 0;
        using var host = Host(() => calls++);

        await host.Client.GetGlobalAchievementPercentagesAsync(1, Ct);
        Assert.Equal(3, calls);

        calls = 0;
        host.Time.Waits.Clear();
        host.Requests.Apply(new AppSettings { MaxAttempts = 5, BackoffBaseMilliseconds = 100, BatchDelayMilliseconds = 0 });
        await host.Client.GetGlobalAchievementPercentagesAsync(1, Ct);

        Assert.Equal(5, calls);
        Assert.Equal([100, 200, 400, 800], host.Time.Waits.Select(w => (int)w.TotalMilliseconds).ToArray());
    }

    [Fact]
    public async Task TheSavedBatchDelayBecomesTheRequestSpacing()
    {
        using var host = Host(() => { });

        host.Requests.Apply(new AppSettings { MaxAttempts = 1, BatchDelayMilliseconds = 123 });
        await host.Client.GetGlobalAchievementPercentagesAsync(1, Ct);

        Assert.Equal([123], host.Time.Waits.Select(w => (int)w.TotalMilliseconds).ToArray());
    }

    [Fact]
    public async Task TheSavedConcurrencyLimitsRequestsInFlight()
    {
        var inFlight = 0;
        var max = 0;
        using var host = new SteamTestHost(
            new SlowHandler(async () =>
            {
                var now = Interlocked.Increment(ref inFlight);
                InterlockedMax(ref max, now);
                await Task.Delay(30, Ct);
                Interlocked.Decrement(ref inFlight);
            }),
            "fake-key",
            useRealOptions: true);

        host.Requests.Apply(new AppSettings { Concurrency = 2, MaxAttempts = 1, BatchDelayMilliseconds = 0 });
        await Task.WhenAll(Enumerable.Range(1, 8).Select(i => host.Client.GetPlayerAchievementsAsync("id", i, Ct)));

        Assert.Equal(2, max);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while ((seen = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, seen) != seen)
        {
        }
    }

    private static SteamTestHost Host(Action onRequest) => new(
        new SlowHandler(() =>
        {
            onRequest();
            return Task.CompletedTask;
        }),
        "fake-key",
        useRealOptions: true);

    private sealed class SlowHandler(Func<Task> before) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await before();
            return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        }
    }
}
