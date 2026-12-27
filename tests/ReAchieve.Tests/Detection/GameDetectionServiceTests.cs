using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Tests.Persistence;
using Xunit;

namespace ReAchieve.Tests.Detection;

/// <summary>Persisting detection results (#18) on an in-memory SQLite database. Fake data only.</summary>
public sealed class GameDetectionServiceTests : IDisposable
{
    private const int AppId = 440;
    private const string Name = "Fake Game";

    private static readonly string A = TestDatabase.ProfileA;
    private static readonly string B = TestDatabase.ProfileB;
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();
    private readonly Clock _clock = new() { Now = Start };
    private readonly GameStore _store;
    private readonly NotificationStore _notifications;
    private readonly GameDetectionService _service;

    public GameDetectionServiceTests()
    {
        _database.AddProfiles(A, B);
        _store = new GameStore(_database.Factory, TimeProvider.System);
        _notifications = new NotificationStore(_database.Factory, _clock);
        _service = new GameDetectionService(_store, _clock);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task TheBaselineStoresStateAndOneSnapshotAndMarksNothing()
    {
        await Apply(Fetch(("ACH_A", true), ("ACH_B", false)));

        var game = await LoadGame(A);
        Assert.Equal(Name, game.Name);
        Assert.Equal(2, game.TotalAchievements);
        Assert.Equal(1, game.UnlockedAchievements);
        Assert.True(game.HasAchievements);
        Assert.Null(game.LostCompletionSince);
        Assert.Equal(Start.UtcDateTime, game.LastCheckedAt);
        Assert.Equal(["ACH_A", "ACH_B"], game.Achievements.Select(a => a.ApiName).Order().ToArray());
        var snapshot = Assert.Single(await Snapshots(A));
        Assert.Equal((2, 1, false), (snapshot.Total, snapshot.Unlocked, snapshot.Completed));
        Assert.Empty(await Notifications(A));
    }

    [Fact]
    public async Task LostThenRegainedSetsAndClearsTheMarker()
    {
        await Apply(Fetch(("ACH_A", true), ("ACH_B", true)));
        var lostAt = Later(1);
        await Apply(Fetch(("ACH_A", true), ("ACH_B", true), ("ACH_C", false)));

        var game = await LoadGame(A);
        Assert.Equal(lostAt.UtcDateTime, game.LostCompletionSince);
        Assert.Equal(
            [NotificationType.LostCompletion, NotificationType.NewAchievements],
            (await Notifications(A)).Select(n => n.Type).ToArray());

        Later(1);
        await Apply(Fetch(("ACH_A", true), ("ACH_B", true), ("ACH_C", true)));

        game = await LoadGame(A);
        Assert.Null(game.LostCompletionSince);
        Assert.Equal(3, (await Snapshots(A)).Count);
        Assert.Equal(NotificationType.CompletionRegained, (await Notifications(A))[^1].Type);
    }

    [Fact]
    public async Task LostThenUnchangedKeepsTheMarkerAndRepeatsNothing()
    {
        await Apply(Fetch(("ACH_A", true)));
        var lostAt = Later(1);
        await Apply(Fetch(("ACH_A", true), ("ACH_B", false)));
        Later(1);
        await Apply(Fetch(("ACH_A", true), ("ACH_B", false)));

        var game = await LoadGame(A);
        Assert.Equal(lostAt.UtcDateTime, game.LostCompletionSince);
        Assert.Equal(2, (await Snapshots(A)).Count);
        Assert.Equal(2, (await Notifications(A)).Count);
    }

    [Fact]
    public async Task AnUnmarkedLossSeenAgainUnchangedIsMarkedOnceWithoutASnapshot()
    {
        await Apply(Fetch(("ACH_A", true)));
        Later(1);
        await Apply(Fetch(("ACH_A", true), ("ACH_B", false)));
        await ClearMarker(A);
        var countBefore = (await Notifications(A)).Count;

        var markedAt = Later(1);
        var outcome = await Apply(Fetch(("ACH_A", true), ("ACH_B", false)));

        Assert.False(outcome.Diff!.SnapshotRequired);
        Assert.Equal(markedAt.UtcDateTime, (await LoadGame(A)).LostCompletionSince);
        Assert.Equal(2, (await Snapshots(A)).Count);
        Assert.Equal(countBefore + 1, (await Notifications(A)).Count);

        Later(1);
        await Apply(Fetch(("ACH_A", true), ("ACH_B", false)));

        Assert.Equal(markedAt.UtcDateTime, (await LoadGame(A)).LostCompletionSince);
        Assert.Equal(countBefore + 1, (await Notifications(A)).Count);
    }

    [Fact]
    public async Task AcknowledgingTheMessageNeverClearsTheMarker()
    {
        await Apply(Fetch(("ACH_A", true)));
        var lostAt = Later(1);
        await Apply(Fetch(("ACH_A", false)));
        var message = Assert.Single(await Notifications(A), n => n.Type == NotificationType.LostCompletion);
        Assert.True(message.ManualAcknowledge);

        await _notifications.AcknowledgeAsync(A, message.Id, Ct);
        Later(1);
        await Apply(Fetch(("ACH_A", false)));

        Assert.Equal(lostAt.UtcDateTime, (await LoadGame(A)).LostCompletionSince);
        Assert.Single(await Notifications(A));
    }

    [Fact]
    public async Task ApplyingTheSameFetchTwiceAddsNothing()
    {
        await Apply(Fetch(("ACH_A", true)));
        Later(1);
        var fetch = Fetch(("ACH_A", true), ("ACH_B", false));
        await Apply(fetch);
        var snapshots = (await Snapshots(A)).Count;
        var notifications = (await Notifications(A)).Count;

        var outcome = await Apply(fetch);

        Assert.Empty(outcome.Events);
        Assert.Equal(snapshots, (await Snapshots(A)).Count);
        Assert.Equal(notifications, (await Notifications(A)).Count);
        Assert.Equal(2, (await LoadGame(A)).Achievements.Count);
    }

    public static TheoryData<string> UnknownFetches => ["missing", "failed", "authorization", "emptied", "corrupt"];

    [Theory]
    [MemberData(nameof(UnknownFetches))]
    public async Task AnUnknownOutcomeChangesNothing(string kind)
    {
        await Apply(Fetch(("ACH_A", true)));
        Later(1);
        await Apply(Fetch(("ACH_A", true), ("ACH_B", false)));
        AchievementsResult? fetched = kind switch
        {
            "missing" => null,
            "failed" => new AchievementsResult.Failed("fake failure", 500),
            "authorization" => new AchievementsResult.AuthorizationFailed("fake", 401),
            "emptied" => new AchievementsResult.NoAchievements(),
            _ => Fetch(("ACH_A", true), ("ACH_A", false)),
        };
        var before = await State(A);

        Later(1);
        var outcome = await Apply(fetched);

        Assert.True(outcome.IsUnknown);
        Assert.Equal(before, await State(A));
    }

    [Fact]
    public async Task CurrentStateFollowsTheFetchAndKeepsCachedDisplayData()
    {
        await Apply(new AchievementsResult.Achievements(
        [
            new PlayerAchievement("ACH_A", false, null, "Alpha", "First"),
            new PlayerAchievement("ACH_B", true, Start.AddDays(-1), "Beta", "Second"),
        ]));
        var unlockAt = Start.AddHours(5);
        Later(1);

        await Apply(new AchievementsResult.Achievements(
        [
            new PlayerAchievement("ACH_A", true, unlockAt, null, null),
            new PlayerAchievement("ACH_C", false, null, "Gamma", null),
        ]));

        var achievements = (await LoadGame(A)).Achievements.OrderBy(a => a.ApiName).ToList();
        Assert.Equal(["ACH_A", "ACH_C"], achievements.Select(a => a.ApiName).ToArray());
        Assert.True(achievements[0].Unlocked);
        Assert.Equal(unlockAt.UtcDateTime, achievements[0].UnlockedAt);
        Assert.Equal(("Alpha", "First"), (achievements[0].DisplayName, achievements[0].Description));
        Assert.Equal("Gamma", achievements[1].DisplayName);
    }

    [Fact]
    public async Task ANoAchievementGameGetsAnEmptyBaseline()
    {
        await Apply(new AchievementsResult.NoAchievements());

        var game = await LoadGame(A);
        Assert.False(game.HasAchievements);
        Assert.Empty(game.Achievements);
        var snapshot = Assert.Single(await Snapshots(A));
        Assert.Equal(0, snapshot.Total);
    }

    [Fact]
    public async Task EachProfileKeepsItsOwnState()
    {
        await Apply(Fetch(("ACH_A", true)));
        Later(1);
        await Apply(Fetch(("ACH_A", true), ("ACH_B", false)));

        Assert.Null(await _store.FindAsync(B, AppId, Ct));
        await _service.ApplyAsync(B, AppId, Name, Fetch(("ACH_A", false)), cancellationToken: Ct);

        Assert.Null((await LoadGame(B)).LostCompletionSince);
        Assert.Empty(await Notifications(B));
        Assert.Single(await Snapshots(B));
        Assert.NotNull((await LoadGame(A)).LostCompletionSince);
        Assert.Equal(2, (await Snapshots(A)).Count);
    }

    [Fact]
    public async Task AFailedSaveLeavesNoPartOfTheResult()
    {
        await Apply(Fetch(("ACH_A", true)));
        var before = await State(A);

        // A database-level failure on the last insert (the messages): it must roll back the state and snapshot too.
        await using (var context = _database.Factory.CreateWithoutProfile())
        {
            await context.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER FailNotifications BEFORE INSERT ON Notifications BEGIN SELECT RAISE(ABORT, 'fake failure'); END;", Ct);
        }

        Later(1);
        await Assert.ThrowsAsync<DbUpdateException>(() => Apply(Fetch(("ACH_A", true), ("ACH_B", false))));

        Assert.Equal(before, await State(A));
        Assert.Null((await LoadGame(A)).LostCompletionSince);
    }

    [Fact]
    public async Task ANoAchievementGameGainingAchievementsSavesAManualMessageAndNoMarker()
    {
        await Apply(new AchievementsResult.NoAchievements());
        Later(1);
        await Apply(Fetch(("ACH_A", false)));

        var message = Assert.Single(await Notifications(A));
        Assert.Equal(NotificationType.NoAchievementGameGainedAchievements, message.Type);
        Assert.True(message.ManualAcknowledge);
        Assert.Null((await LoadGame(A)).LostCompletionSince);
        Assert.Equal(2, (await Snapshots(A)).Count);
    }

    [Fact]
    public async Task ARemovalKeepsHistoryAndStoresItsMessageWithTheRowDeletion()
    {
        await Apply(Fetch(("ACH_A", true), ("ACH_B", false)));
        Later(1);
        await Apply(Fetch(("ACH_A", true)));

        var snapshots = await Snapshots(A);
        Assert.Equal([2, 1], snapshots.Select(s => s.Total).ToArray());
        Assert.Equal(NotificationType.AchievementsRemoved, Assert.Single(await Notifications(A)).Type);
        Assert.Equal("ACH_A", Assert.Single((await LoadGame(A)).Achievements).ApiName);
    }

    [Fact]
    public async Task AppliesForTheSameGameRunOneAtATime()
    {
        var store = new OverlapStore();
        var service = new GameDetectionService(store, _clock);

        await Task.WhenAll(
            service.ApplyAsync(A, AppId, Name, Fetch(("ACH_A", true)), cancellationToken: Ct),
            service.ApplyAsync(A, AppId, Name, Fetch(("ACH_A", true)), cancellationToken: Ct),
            service.ApplyAsync(B, AppId, Name, Fetch(("ACH_A", true)), cancellationToken: Ct));

        Assert.Equal(1, store.MaxOverlap[A]);
        Assert.Equal(3, store.Saves);
    }

    [Fact]
    public async Task SavingKeepsPlaytimeWrittenByOthers()
    {
        await Apply(Fetch(("ACH_A", true)));
        var stored = await _store.FindAsync(A, AppId, Ct);
        await using (var context = _database.Factory.CreateForProfile(A))
        {
            await context.Games.ExecuteUpdateAsync(s => s.SetProperty(g => g.PlaytimeMinutes, 99), Ct);
        }

        var fetch = Fetch(("ACH_A", true), ("ACH_B", false));
        var result = GameDetectionService.BuildResult(
            AppId, Name, stored, fetch, EventDetector.Detect(AppId, Name, stored, fetch), _clock.Now.UtcDateTime)!;
        await _store.SaveAsync(A, result, Ct);

        Assert.Equal(99, (await LoadGame(A)).PlaytimeMinutes);
    }

    [Fact]
    public void TheResultBuilderFollowsTheEventsForTheMarker()
    {
        var since = new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        var stored = new StoredGame(
            new Game { AppId = AppId, Name = Name, LostCompletionSince = since },
            new GameSnapshot { AppId = AppId, Total = 1, Unlocked = 0, ApiNames = ApiNameSet.Encode(["ACH_A"]) },
            WasEverCompleted: true);
        var fetch = Fetch(("ACH_A", true));
        var outcome = EventDetector.Detect(AppId, Name, stored, fetch);

        var regained = GameDetectionService.BuildResult(AppId, Name, stored, fetch, outcome, Start.UtcDateTime)!;

        Assert.Null(regained.Game.LostCompletionSince);
        Assert.Single(regained.Notifications);
        Assert.Null(GameDetectionService.BuildResult(AppId, Name, stored, null, EventDetector.Detect(AppId, Name, stored, null), Start.UtcDateTime));
    }

    private static AchievementsResult.Achievements Fetch(params (string ApiName, bool Unlocked)[] items) =>
        new([.. items.Select(i => new PlayerAchievement(i.ApiName, i.Unlocked, i.Unlocked ? Start : null, null, null))]);

    private DateTimeOffset Later(int hours) => _clock.Now = _clock.Now.AddHours(hours);

    private Task<DetectionOutcome> Apply(AchievementsResult? fetched) =>
        _service.ApplyAsync(A, AppId, Name, fetched, cancellationToken: Ct);

    private async Task<Game> LoadGame(string profileId)
    {
        await using var context = _database.Factory.CreateForProfile(profileId);
        return await context.Games.AsNoTracking().Include(g => g.Achievements).SingleAsync(g => g.AppId == AppId, Ct);
    }

    private async Task<List<GameSnapshot>> Snapshots(string profileId)
    {
        await using var context = _database.Factory.CreateForProfile(profileId);
        return await context.GameSnapshots.AsNoTracking().OrderBy(s => s.Id).ToListAsync(Ct);
    }

    private async Task<List<Notification>> Notifications(string profileId)
    {
        await using var context = _database.Factory.CreateForProfile(profileId);
        return await context.Notifications.AsNoTracking().OrderBy(n => n.Id).ToListAsync(Ct);
    }

    private async Task ClearMarker(string profileId)
    {
        await using var context = _database.Factory.CreateForProfile(profileId);
        await context.Games.ExecuteUpdateAsync(s => s.SetProperty(g => g.LostCompletionSince, (DateTime?)null), Ct);
    }

    /// <summary>Everything a save could change, as one comparable string.</summary>
    private async Task<string> State(string profileId)
    {
        var game = await LoadGame(profileId);
        var achievements = string.Join(';', game.Achievements.OrderBy(a => a.ApiName).Select(a => $"{a.ApiName}:{a.Unlocked}:{a.UnlockedAt:O}"));
        return string.Join('|',
            game.Name, game.TotalAchievements, game.UnlockedAchievements, game.HasAchievements, game.LostCompletionSince?.ToString("O"),
            game.LastCheckedAt?.ToString("O"), achievements, (await Snapshots(profileId)).Count, (await Notifications(profileId)).Count);
    }

    /// <summary>A fake store with no database that records how many applies per profile overlap.</summary>
    private sealed class OverlapStore : IGameStore
    {
        private readonly Lock _lock = new();
        private readonly Dictionary<string, int> _active = [];

        public Dictionary<string, int> MaxOverlap { get; } = [];

        public int Saves { get; private set; }

        public Task<IReadOnlyCollection<int>> ListAppIdsAsync(
            string profileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyCollection<IncompleteGame>> ListIncompleteGamesAsync(
            string profileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task UpdatePlaytimeAtFetchAsync(
            string profileId, IReadOnlyCollection<OwnedGame> fetched, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyCollection<int>> ListCheckedSinceAsync(
            string profileId, DateTime sinceUtc, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SetIgnoredInNextToGetAsync(
            string profileId, int appId, bool ignored, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task UpdatePlayAsync(
            string profileId, IReadOnlyCollection<OwnedGame> owned, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SetLostCompletionAsync(
            string profileId, int appId, DateTime? sinceUtc, bool byHand, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task UpdateRecentPlaytimeAsync(
            string profileId, IReadOnlyCollection<OwnedGame> owned, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public async Task<StoredGame?> FindAsync(string profileId, int appId, CancellationToken cancellationToken = default)
        {
            lock (_lock)
            {
                _active[profileId] = _active.GetValueOrDefault(profileId) + 1;
                MaxOverlap[profileId] = Math.Max(MaxOverlap.GetValueOrDefault(profileId), _active[profileId]);
            }

            await Task.Delay(50, cancellationToken);
            return null;
        }

        public async Task SaveAsync(string profileId, GameDetectionResult result, CancellationToken cancellationToken = default)
        {
            await Task.Delay(10, cancellationToken);
            lock (_lock)
            {
                _active[profileId]--;
                Saves++;
            }
        }
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
