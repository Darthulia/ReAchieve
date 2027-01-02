using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Notifications;
using ReAchieve.Core.OwnedGames;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Tests.Persistence;
using Xunit;

namespace ReAchieve.Tests.Refresh;

/// <summary>The hard refresh (#21) with a fake Steam client on in-memory SQLite. Fake data only.</summary>
public sealed partial class RefreshServiceTests : IDisposable
{
    private const int Complete = 10;
    private const int Incomplete = 20;
    private const int NoAchievements = 30;
    private const int Broken = 40;

    private static readonly string A = TestDatabase.ProfileA;
    private static readonly string B = TestDatabase.ProfileB;
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();
    private readonly Clock _clock = new() { Now = Start };
    private readonly FakeSteam _steam = new();
    private readonly FakeSettings _settings = new();
    private readonly FakeRequestSettings _requests = new();
    private readonly FakeDiagnostics _diagnostics = new();
    private readonly RefreshCoordinator _coordinator = new();
    private readonly RefreshProgressService _progress = new();
    private readonly GameStore _games;
    private readonly RefreshLogStore _log;
    private readonly NotificationStore _notifications;

    public RefreshServiceTests()
    {
        _database.AddProfiles(A, B);
        _games = new GameStore(_database.Factory, _clock);
        _log = new RefreshLogStore(_database.Factory, _clock);
        _notifications = new NotificationStore(_database.Factory, _clock);

        _steam.Add(Complete, "Complete", Fetch(("ACH_A", true)), playtime: 100, lastPlayed: Start.AddDays(-1));
        _steam.Add(Incomplete, "Incomplete", Fetch(("ACH_A", true), ("ACH_B", false)));
        _steam.Add(NoAchievements, "No achievements", new AchievementsResult.NoAchievements());
        _steam.Add(Broken, "Broken", new AchievementsResult.Failed("Steam returned HTTP 500 after retries.", 500));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task ItReportsHowManyOwnedGamesHaveALastPlayedDate()
    {
        await Service().RunHardAsync(A, Ct);

        Assert.Equal((4, 1, 0), Assert.Single(_diagnostics.OwnedReads));
    }

    [Fact]
    public async Task TheFirstRefreshStoresABaselineForEveryGame()
    {
        var summary = await Service().RunHardAsync(A, Ct);

        Assert.True(summary.Started);
        Assert.Equal(RefreshOutcome.Succeeded, summary.Outcome);
        Assert.Equal((4, 0, 0), (summary.GamesChecked, summary.GamesChanged, summary.Events));
        Assert.Equal([new FailedGame(Broken, "Broken")], summary.FailedGames);

        var games = await Games(A);
        Assert.Equal([Complete, Incomplete, NoAchievements], games.Keys.Order().ToArray());
        Assert.False(games[NoAchievements].HasAchievements);
        Assert.Equal(100, games[Complete].PlaytimeMinutes);
        Assert.Equal(Start.AddDays(-1).UtcDateTime, games[Complete].LastPlayedAt);
        Assert.All(games.Values, g => Assert.Null(g.LostCompletionSince));

        var row = Assert.Single(await _log.ListAsync(A, Ct));
        Assert.Equal((RefreshMode.Hard, RefreshOutcome.Succeeded), (row.Mode, row.Outcome));
        Assert.Equal((4, 0, 0, 1), (row.GamesChecked, row.GamesChanged, row.Events, row.GamesFailed));
        Assert.Equal([new FailedGame(Broken, "Broken")], FailedGameList.Decode(row.FailedGames));

        var message = Assert.Single(await _notifications.ListAsync(A, Ct));
        Assert.Equal(NotificationType.RefreshFinished, message.Type);
        Assert.Contains("4 games", message.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALaterRefreshDetectsChangesAndKeepsFailedGamesUntouched()
    {
        _steam.Results[Broken] = Fetch(("ACH_A", true));
        await Service().RunHardAsync(A, Ct);

        _steam.Results[Complete] = Fetch(("ACH_A", true), ("ACH_NEW", false));
        _steam.Results[Incomplete] = Fetch(("ACH_A", true), ("ACH_B", true));
        _steam.Results[NoAchievements] = Fetch(("ACH_Z", false));
        _steam.Results[Broken] = new AchievementsResult.Failed("Steam returned HTTP 500 after retries.", 500);

        var summary = await Service().RunHardAsync(A, Ct);

        // Lost completion and new achievement on one game, gained achievements on another.
        Assert.Equal((4, 3, 3), (summary.GamesChecked, summary.GamesChanged, summary.Events));
        Assert.Equal([new FailedGame(Broken, "Broken")], summary.FailedGames);

        var games = await Games(A);
        Assert.NotNull(games[Complete].LostCompletionSince);
        Assert.True(games[NoAchievements].HasAchievements);
        Assert.Equal((1, 1), (games[Broken].TotalAchievements, games[Broken].UnlockedAchievements));
        Assert.Null(games[Broken].LostCompletionSince);

        var types = (await _notifications.ListAsync(A, Ct)).Select(n => n.Type).ToList();
        Assert.Single(types, NotificationType.LostCompletion);
        Assert.Single(types, NotificationType.NewAchievements);
        Assert.Single(types, NotificationType.NoAchievementGameGainedAchievements);
        Assert.Equal(2, types.Count(t => t == NotificationType.RefreshFinished));
    }

    [Fact]
    public async Task NoAchievementGamesAreCheckedOnEveryHardRefresh()
    {
        await Service().RunHardAsync(A, Ct);
        await Service().RunHardAsync(A, Ct);

        Assert.Equal(2, _steam.Fetches.Count(id => id == NoAchievements));
    }

    [Fact]
    public async Task AnAuthorizationFailureForOneGameLeavesThatGameUnknown()
    {
        _steam.Results[Complete] = Fetch(("ACH_A", true));
        await Service().RunHardAsync(A, Ct);
        _steam.Results[Complete] = new AchievementsResult.AuthorizationFailed("Steam rejected the API key (HTTP 403).", 403);

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Succeeded, summary.Outcome);
        Assert.Contains(new FailedGame(Complete, "Complete"), summary.FailedGames);
        Assert.Equal(0, summary.Events);
        Assert.Equal(1, (await Games(A))[Complete].UnlockedAchievements);
    }

    [Fact]
    public async Task AGameMissingFromTheOwnedListIsLeftAsItWas()
    {
        await Service().RunHardAsync(A, Ct);
        var before = (await Games(A))[Complete];
        _steam.Owned.RemoveAll(g => g.AppId == Complete);
        _clock.Now = Start.AddDays(1);

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(3, summary.GamesChecked);
        Assert.DoesNotContain(summary.FailedGames, f => f.AppId == Complete);
        var after = (await Games(A))[Complete];
        Assert.Equal(
            (before.LastCheckedAt, before.PlaytimeMinutes, before.UnlockedAchievements),
            (after.LastCheckedAt, after.PlaytimeMinutes, after.UnlockedAchievements));
    }

    [Fact]
    public async Task PlaytimeAndLastPlayedFollowTheOwnedList()
    {
        await Service().RunHardAsync(A, Ct);
        _steam.Owned[0] = new OwnedGame(Complete, "Complete", TimeSpan.FromMinutes(250), Start);
        _steam.Owned[0] = _steam.Owned[0] with { LastPlayed = Start };
        _steam.Owned[1] = new OwnedGame(Incomplete, "Incomplete", TimeSpan.FromMinutes(5), null);

        await Service().RunHardAsync(A, Ct);

        var games = await Games(A);
        Assert.Equal((250, Start.UtcDateTime), (games[Complete].PlaytimeMinutes, games[Complete].LastPlayedAt!.Value));
        Assert.Equal((5, (DateTime?)null), (games[Incomplete].PlaytimeMinutes, games[Incomplete].LastPlayedAt));
    }

    [Theory]
    [InlineData(RefreshMode.Hard)]
    [InlineData(RefreshMode.Soft)]
    public async Task RecentPlaytimeIsSavedAndClearedForEveryGame(RefreshMode mode)
    {
        await Service().RunHardAsync(A, Ct);
        SetRecent(Complete, 30);
        SetRecent(Incomplete, 45);
        _clock.Now = Start.AddHours(1);

        await Bulk(mode);

        // A soft refresh does not fetch the completed game, but its two-week playtime is still read.
        var games = await Games(A);
        Assert.Equal((30, _clock.Now.UtcDateTime), Recent(games[Complete]));
        Assert.Equal((45, _clock.Now.UtcDateTime), Recent(games[Incomplete]));
        Assert.Equal((4, 1, 2), _diagnostics.OwnedReads[^1]);

        SetRecent(Complete, 0);
        _steam.Owned.RemoveAll(g => g.AppId == Incomplete);

        await Bulk(mode);

        games = await Games(A);
        Assert.Equal((0, (DateTime?)null), (games[Complete].RecentPlaytimeMinutes, games[Complete].RecentPlaytimeReadAt));
        Assert.Equal((0, (DateTime?)null), (games[Incomplete].RecentPlaytimeMinutes, games[Incomplete].RecentPlaytimeReadAt));
    }

    private Task Bulk(RefreshMode mode) =>
        mode == RefreshMode.Soft ? Service().RunSoftAsync(A, Ct) : Service().RunHardAsync(A, Ct);

    private void SetRecent(int appId, int minutes)
    {
        var index = _steam.Owned.FindIndex(g => g.AppId == appId);
        _steam.Owned[index] = _steam.Owned[index] with { RecentPlaytime = TimeSpan.FromMinutes(minutes) };
    }

    private static (int, DateTime) Recent(Game game) =>
        (game.RecentPlaytimeMinutes, game.RecentPlaytimeReadAt!.Value);

    [Fact]
    public async Task AGameListedTwiceIsCheckedOnce()
    {
        _steam.Owned.Add(_steam.Owned[0]);

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(4, summary.GamesChecked);
        Assert.Single(_steam.Fetches, id => id == Complete);
    }

    [Fact]
    public async Task SettingsAreReadOnceAndHandedToTheSteamClientBeforeTheFirstCall()
    {
        _settings.Value = new AppSettings { Concurrency = 2, MaxAttempts = 7 };
        _steam.OnOwned = () => Assert.Equal(7, Assert.Single(_requests.Applied).MaxAttempts);

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Succeeded, summary.Outcome);
        Assert.Equal(1, _settings.Loads);
        Assert.Single(_requests.Applied);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task NoMoreGamesAreFetchedAtOnceThanTheConcurrencySetting(int concurrency)
    {
        for (var appId = 100; appId < 112; appId++)
        {
            _steam.Add(appId, "Game " + appId, Fetch(("ACH_A", false)));
        }

        _settings.Value = new AppSettings { Concurrency = concurrency };
        _steam.FetchDelay = TimeSpan.FromMilliseconds(30);

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(16, summary.GamesChecked);
        Assert.Equal(concurrency, _steam.MaxInFlight);
    }

    [Fact]
    public async Task ProgressCountsEveryGameAndEndsWithTheResult()
    {
        var states = new List<RefreshProgress>();
        using var subscription = _progress.Subscribe(states.Add);

        await Service().RunHardAsync(A, Ct);

        Assert.Contains(states, s => s.IsRunning && s.Total == 4 && s.Done == 4 && s.Failed == 1);
        Assert.Contains(states, s => s.CurrentGame == "Complete");
        var last = _progress.Current;
        Assert.False(last.IsRunning);
        Assert.Equal((RefreshOutcome.Succeeded, 4, 4, 1),
            (last.LastResult!.Outcome, last.LastResult.Done, last.LastResult.Total, last.LastResult.Failed));
    }

    [Fact]
    public async Task ASecondBulkRefreshIsRefusedAndWritesNothing()
    {
        using var held = _coordinator.TryStartBulk(RefreshMode.Soft).Lease;

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.False(summary.Started);
        Assert.Equal("A soft refresh is already running.", summary.Message);
        Assert.Empty(await _log.ListAsync(A, Ct));
        Assert.Equal(0, _steam.OwnedCalls);
    }

    [Fact]
    public async Task AGameBeingRefreshedOnItsOwnIsWaitedFor()
    {
        var held = _coordinator.TryStartGame(A, Complete).Lease!;

        var run = Service().RunHardAsync(A, Ct);
        await Task.Delay(200, Ct);

        Assert.False(run.IsCompleted);
        Assert.DoesNotContain(Complete, _steam.Fetches);
        held.Dispose();
        var summary = await run;
        Assert.Equal(4, summary.GamesChecked);
    }

    [Fact]
    public async Task CancellingRecordsACancelledRefreshAndFreesTheSlot()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _settings.Value = new AppSettings { Concurrency = 1 };
        _steam.OnFetch = appId =>
        {
            if (appId == Incomplete)
            {
                cancel.Cancel();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Service().RunHardAsync(A, cancel.Token));

        var row = Assert.Single(await _log.ListAsync(A, Ct));
        Assert.Equal((RefreshOutcome.Cancelled, 1), (row.Outcome, row.GamesChecked));
        Assert.Equal(RefreshOutcome.Cancelled, _progress.Current.LastResult!.Outcome);
        Assert.DoesNotContain(NoAchievements, _steam.Fetches);
        Assert.Empty(await Games(A));
        Assert.True(_coordinator.TryStartBulk(RefreshMode.Hard).Started);
    }

    [Theory]
    [MemberData(nameof(OwnedListFailures))]
    public async Task AFailedOwnedListEndsTheRefreshAsFailedWithoutDataChanges(Exception error, string expected)
    {
        _steam.OnOwned = () => throw error;

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Failed, summary.Outcome);
        Assert.StartsWith(expected, summary.Message, StringComparison.Ordinal);
        Assert.Empty(await Games(A));
        await SingleFailureMessage(summary);
        Assert.Equal(RefreshOutcome.Failed, Assert.Single(await _log.ListAsync(A, Ct)).Outcome);
        Assert.Equal(summary.Message, _progress.Current.LastResult!.Message);
        Assert.Same(error, Assert.Single(_diagnostics.Stopped));
        Assert.True(_coordinator.TryStartBulk(RefreshMode.Hard).Started);
    }

    public static TheoryData<Exception, string> OwnedListFailures() => new()
    {
        { new SteamApiException("Steam returned HTTP 500.", 500), "Steam returned HTTP 500." },
        { new InvalidOperationException("internal detail"), "The refresh stopped because of an unexpected error." },
    };

    [Fact]
    public async Task FailedGamesAreReportedForTheLog()
    {
        await Service().RunHardAsync(A, Ct);

        Assert.Equal([(Broken, "Steam returned HTTP 500 after retries.")], _diagnostics.Failed);
    }

    [Fact]
    public async Task OnlyTheNamedProfileIsReadAndWritten()
    {
        await Service().RunHardAsync(B, Ct);
        _steam.Owned[0] = new OwnedGame(Complete, "Complete", TimeSpan.FromMinutes(999), Start);

        await Service().RunHardAsync(A, Ct);

        Assert.Equal(100, (await Games(B))[Complete].PlaytimeMinutes);
        Assert.Equal(999, (await Games(A))[Complete].PlaytimeMinutes);
        Assert.Single(await _log.ListAsync(B, Ct));
    }

    [Fact]
    public async Task AProfileIdThatIsNotASteamIdIsRejected() =>
        await Assert.ThrowsAsync<ArgumentException>(() => Service().RunHardAsync("someone", Ct));

    private RefreshService Service(
        IGameStore? games = null, ISteamApiClient? client = null, IOwnedGamesRule[]? rules = null)
    {
        games ??= _games;
        return new RefreshService(
            () => client ?? _steam,
            new OwnedGamesRules(rules ?? []),
            games,
            new GameDetectionService(games, _clock),
            _settings,
            _requests,
            _log,
            new NotificationService(_notifications, _clock),
            _coordinator,
            _progress,
            _diagnostics);
    }

    private static AchievementsResult.Achievements Fetch(params (string ApiName, bool Unlocked)[] items) =>
        new([.. items.Select(i => new PlayerAchievement(i.ApiName, i.Unlocked, i.Unlocked ? Start : null, null, null))]);

    private async Task<Dictionary<int, Game>> Games(string profileId)
    {
        await using var context = _database.Factory.CreateForProfile(profileId);
        return await context.Games.AsNoTracking().ToDictionaryAsync(g => g.AppId, Ct);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeSteam : ISteamApiClient
    {
        private readonly Lock _sync = new();
        private int _inFlight;

        public List<OwnedGame> Owned { get; } = [];

        public Dictionary<int, AchievementsResult> Results { get; } = [];

        public List<int> Fetches { get; } = [];

        public int OwnedCalls { get; private set; }

        public int MaxInFlight { get; private set; }

        public TimeSpan FetchDelay { get; set; }

        public Action? OnOwned { get; set; }

        public Action<int>? OnFetch { get; set; }

        public Func<int, CancellationToken, Task>? OnFetchAsync { get; set; }

        public void Add(int appId, string name, AchievementsResult result, int playtime = 0, DateTimeOffset? lastPlayed = null)
        {
            Owned.Add(new OwnedGame(appId, name, TimeSpan.FromMinutes(playtime), lastPlayed));
            Results[appId] = result;
        }

        public Task<IReadOnlyList<OwnedGame>> GetOwnedGamesAsync(string steamId, CancellationToken cancellationToken = default)
        {
            OwnedCalls++;
            OnOwned?.Invoke();
            return Task.FromResult<IReadOnlyList<OwnedGame>>([.. Owned]);
        }

        public async Task<AchievementsResult> GetPlayerAchievementsAsync(
            string steamId, int appId, CancellationToken cancellationToken = default)
        {
            lock (_sync)
            {
                Fetches.Add(appId);
                MaxInFlight = Math.Max(MaxInFlight, ++_inFlight);
            }

            try
            {
                OnFetch?.Invoke(appId);
                if (OnFetchAsync is not null)
                {
                    await OnFetchAsync(appId, cancellationToken);
                }

                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(FetchDelay, cancellationToken);
                return Results[appId];
            }
            finally
            {
                lock (_sync)
                {
                    _inFlight--;
                }
            }
        }

        public Task<PlayerSummary?> GetPlayerSummaryAsync(string steamId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<SteamResult<GameSchema>> GetSchemaForGameAsync(int appId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<SteamResult<IReadOnlyList<GlobalAchievementPercentage>>> GetGlobalAchievementPercentagesAsync(
            int appId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeSettings : ISettingsStore
    {
        public AppSettings Value { get; set; } = new();

        public int Loads { get; private set; }

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
        {
            Loads++;
            return Task.FromResult(Value with { });
        }

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ResetAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeRequestSettings : ISteamRequestSettings
    {
        public List<AppSettings> Applied { get; } = [];

        public void Apply(AppSettings settings) => Applied.Add(settings);
    }

    private sealed class FakeDiagnostics : IRefreshDiagnostics
    {
        private readonly Lock _sync = new();

        public List<(int AppId, string Reason)> Failed { get; } = [];

        public List<Exception> Stopped { get; } = [];

        public List<(int Games, int WithLastPlayed, int WithRecentPlaytime)> OwnedReads { get; } = [];

        public void OwnedGamesRead(int games, int withLastPlayed, int withRecentPlaytime) =>
            OwnedReads.Add((games, withLastPlayed, withRecentPlaytime));

        public void GameFailed(int appId, string reason)
        {
            lock (_sync)
            {
                Failed.Add((appId, reason));
            }
        }

        public List<(int AppId, Exception Error)> Errors { get; } = [];

        public List<string> Aborted { get; } = [];

        public void RefreshStopped(RefreshMode mode, Exception error) => Stopped.Add(error);

        public void RefreshAborted(RefreshMode mode, string reason) => Aborted.Add(reason);

        public void GameError(int appId, Exception error)
        {
            lock (_sync)
            {
                Errors.Add((appId, error));
            }
        }
    }

    private sealed class HookedStore(IGameStore inner, int? failingAppId = null, Action? onSave = null, bool failEverySave = false)
        : IGameStore
    {
        public Task<StoredGame?> FindAsync(string profileId, int appId, CancellationToken cancellationToken = default) =>
            inner.FindAsync(profileId, appId, cancellationToken);

        public Task<IReadOnlyCollection<int>> ListAppIdsAsync(
            string profileId, CancellationToken cancellationToken = default) =>
            inner.ListAppIdsAsync(profileId, cancellationToken);

        public Task<IReadOnlyCollection<IncompleteGame>> ListIncompleteGamesAsync(
            string profileId, CancellationToken cancellationToken = default) =>
            inner.ListIncompleteGamesAsync(profileId, cancellationToken);

        public Task UpdatePlaytimeAtFetchAsync(
            string profileId, IReadOnlyCollection<OwnedGame> fetched, CancellationToken cancellationToken = default) =>
            inner.UpdatePlaytimeAtFetchAsync(profileId, fetched, cancellationToken);

        public Task<IReadOnlyCollection<int>> ListCheckedSinceAsync(
            string profileId, DateTime sinceUtc, CancellationToken cancellationToken = default) =>
            inner.ListCheckedSinceAsync(profileId, sinceUtc, cancellationToken);

        public Task SaveAsync(string profileId, GameDetectionResult result, CancellationToken cancellationToken = default)
        {
            onSave?.Invoke();
            return failEverySave || result.Game.AppId == failingAppId
                ? throw new DbUpdateException("fake storage error")
                : inner.SaveAsync(profileId, result, cancellationToken);
        }

        public Task SetIgnoredInNextToGetAsync(
            string profileId, int appId, bool ignored, CancellationToken cancellationToken = default) =>
            inner.SetIgnoredInNextToGetAsync(profileId, appId, ignored, cancellationToken);

        public Task UpdatePlayAsync(
            string profileId, IReadOnlyCollection<OwnedGame> owned, CancellationToken cancellationToken = default) =>
            inner.UpdatePlayAsync(profileId, owned, cancellationToken);

        public Task SetLostCompletionAsync(
            string profileId, int appId, DateTime? sinceUtc, bool byHand, CancellationToken cancellationToken = default) =>
            inner.SetLostCompletionAsync(profileId, appId, sinceUtc, byHand, cancellationToken);

        public Task UpdateRecentPlaytimeAsync(
            string profileId, IReadOnlyCollection<OwnedGame> owned, CancellationToken cancellationToken = default) =>
            inner.UpdateRecentPlaytimeAsync(profileId, owned, cancellationToken);
    }
}
