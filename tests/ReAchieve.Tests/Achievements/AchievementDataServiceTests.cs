using ReAchieve.Core.Achievements;
using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Tests.Persistence;
using ReAchieve.Tests.Refresh;
using Xunit;

namespace ReAchieve.Tests.Achievements;

/// <summary>Lazy loading and caching of schema and global percentages (SPEC 5.2; #35, #36).</summary>
public sealed class AchievementDataServiceTests : IDisposable
{
    private const int AppId = 42;

    private static readonly string A = TestDatabase.ProfileA;

    private readonly TestDatabase _database = new();
    private readonly FakeClock _clock = new();
    private readonly FakeSteam _steam = new();
    private readonly GameStore _games;
    private readonly AchievementDataStore _store;
    private readonly GameDetectionService _detection;
    private readonly AchievementDataService _service;

    public AchievementDataServiceTests()
    {
        _database.AddProfiles(A);
        _games = new GameStore(_database.Factory, TimeProvider.System);
        _store = new AchievementDataStore(_database.Factory);
        _detection = new GameDetectionService(_games, _clock, () => _steam);
        _service = new AchievementDataService(
            () => _steam, _store, _detection, new FakeSettings(), new FakeRequestSettings(), _clock);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task TheSchemaIsLoadedOnce()
    {
        await Fetched("ONE");

        Assert.True(await _service.EnsureSchemaAsync(A, AppId, Ct));
        Assert.False(await _service.EnsureSchemaAsync(A, AppId, Ct));

        Assert.Equal(1, _steam.SchemaCalls);
        var row = Assert.Single(await Rows());
        Assert.Equal("Name ONE", row.DisplayName);
        Assert.Equal("icon", row.IconUrl);
        Assert.True(row.Hidden);
    }

    [Fact]
    public async Task TheSchemaIsFetchedAgainWhenTheAchievementsChangeAndARefreshKeepsIt()
    {
        await Fetched("ONE");
        await _service.EnsureSchemaAsync(A, AppId, Ct);
        await Fetched("ONE");
        Assert.False(await _service.EnsureSchemaAsync(A, AppId, Ct));

        await Fetched("ONE", "TWO");

        Assert.True(await _service.EnsureSchemaAsync(A, AppId, Ct));
        Assert.Equal(2, _steam.SchemaCalls);
        Assert.All(await Rows(), row => Assert.Equal("icon", row.IconUrl));
    }

    [Fact]
    public async Task AFailedSchemaFetchChangesNothingAndIsTriedAgain()
    {
        await Fetched("ONE");
        _steam.Fail = true;

        Assert.False(await _service.EnsureSchemaAsync(A, AppId, Ct));
        Assert.False(await _service.EnsureSchemaAsync(A, AppId, Ct));

        Assert.Equal(2, _steam.SchemaCalls);
        Assert.Null(Assert.Single(await Rows()).IconUrl);
    }

    [Fact]
    public async Task PercentagesAreKeptForSevenDays()
    {
        await Fetched("ONE");

        Assert.Equal(1, await _service.EnsureGlobalPercentsAsync(A, [AppId], cancellationToken: Ct));
        _clock.Now += TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1);
        Assert.Equal(0, await _service.EnsureGlobalPercentsAsync(A, [AppId], cancellationToken: Ct));
        _clock.Now += TimeSpan.FromMinutes(2);
        _steam.Percent = 3;
        Assert.Equal(1, await _service.EnsureGlobalPercentsAsync(A, [AppId], cancellationToken: Ct));

        Assert.Equal(2, _steam.PercentCalls);
        Assert.Equal(3, Assert.Single(await Rows()).GlobalPercent);
    }

    [Fact]
    public async Task AFailedPercentageFetchLeavesTheOldValues()
    {
        await Fetched("ONE");
        await _service.EnsureGlobalPercentsAsync(A, [AppId], cancellationToken: Ct);
        _clock.Now += TimeSpan.FromDays(8);
        _steam.Fail = true;

        Assert.Equal(0, await _service.EnsureGlobalPercentsAsync(A, [AppId], cancellationToken: Ct));

        Assert.Equal(12.5, Assert.Single(await Rows()).GlobalPercent);
    }

    [Fact]
    public async Task TheNewAchievementsMessageNamesTheGlobalPercentage()
    {
        await Fetched("ONE");
        Assert.Equal(0, _steam.PercentCalls);

        var outcome = await Fetched("ONE", "TWO");

        var added = outcome.Events.OfType<DetectionEvent.NewAchievements>().Single().Achievements.Single();
        Assert.Equal(12.5, added.GlobalPercent);
        Assert.Equal(1, _steam.PercentCalls);
    }

    [Fact]
    public async Task AFailedPercentageFetchDoesNotAffectDetection()
    {
        await Fetched("ONE");
        _steam.Fail = true;

        var outcome = await Fetched("ONE", "TWO");

        Assert.False(outcome.IsUnknown);
        Assert.Single(outcome.Events.OfType<DetectionEvent.NewAchievements>());
        Assert.Equal(2, (await Rows()).Count);
    }

    private Task<DetectionOutcome> Fetched(params string[] apiNames) =>
        _detection.ApplyAsync(
            A,
            AppId,
            "Game",
            new AchievementsResult.Achievements([.. apiNames.Select(n => new PlayerAchievement(n, true, null, null, null))]),
            cancellationToken: Ct);

    private async Task<List<GameAchievement>> Rows() => (await _games.FindAsync(A, AppId, Ct))!.Game.Achievements;

    private sealed class FakeSettings : ISettingsStore
    {
        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppSettings());

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ResetAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeRequestSettings : ISteamRequestSettings
    {
        public void Apply(AppSettings settings)
        {
        }
    }

    private sealed class FakeSteam : ISteamApiClient
    {
        public bool Fail { get; set; }

        public double Percent { get; set; } = 12.5;

        public int SchemaCalls { get; private set; }

        public int PercentCalls { get; private set; }

        public Task<SteamResult<GameSchema>> GetSchemaForGameAsync(int appId, CancellationToken cancellationToken = default)
        {
            SchemaCalls++;
            return Task.FromResult<SteamResult<GameSchema>>(Fail
                ? new SteamResult<GameSchema>.Failed("No.")
                : new SteamResult<GameSchema>.Success(new GameSchema(
                [
                    new("ONE", "Name ONE", "Text", "icon", "gray", true),
                    new("TWO", "Name TWO", null, "icon", "gray", false),
                ])));
        }

        public Task<SteamResult<IReadOnlyList<GlobalAchievementPercentage>>> GetGlobalAchievementPercentagesAsync(
            int appId, CancellationToken cancellationToken = default)
        {
            PercentCalls++;
            return Task.FromResult<SteamResult<IReadOnlyList<GlobalAchievementPercentage>>>(Fail
                ? new SteamResult<IReadOnlyList<GlobalAchievementPercentage>>.Failed("No.")
                : new SteamResult<IReadOnlyList<GlobalAchievementPercentage>>.Success(
                    [new("ONE", Percent), new("TWO", Percent)]));
        }

        public Task<IReadOnlyList<OwnedGame>> GetOwnedGamesAsync(string steamId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<AchievementsResult> GetPlayerAchievementsAsync(
            string steamId, int appId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<PlayerSummary?> GetPlayerSummaryAsync(string steamId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
