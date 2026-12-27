using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Steam;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Tests.Persistence;
using Xunit;

namespace ReAchieve.Tests.Detection;

/// <summary>Marking a game as lost completion by hand (#172) on an in-memory SQLite database. Fake data only.</summary>
public sealed class ManualLostCompletionTests : IDisposable
{
    private const int AppId = 440;
    private const string Name = "Fake Game";

    private static readonly string A = TestDatabase.ProfileA;
    private static readonly string B = TestDatabase.ProfileB;
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();
    private readonly Clock _clock = new() { Now = Start };
    private readonly GameDetectionService _detection;
    private readonly ManualLostCompletionService _service;

    public ManualLostCompletionTests()
    {
        _database.AddProfiles(A, B);
        var store = new GameStore(_database.Factory, TimeProvider.System);
        _detection = new GameDetectionService(store, _clock);
        _service = new ManualLostCompletionService(store, _detection, _clock);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task AnIncompleteGameIsMarkedByHandWithoutAMessage()
    {
        await Apply(A, Fetch(("ACH_A", true), ("ACH_B", false)));
        var markedAt = Later(1);

        Assert.True(await _service.MarkAsync(A, AppId, Ct));

        var game = await LoadGame(A);
        Assert.Equal(markedAt.UtcDateTime, game.LostCompletionSince);
        Assert.True(game.LostCompletionByHand);
        Assert.Empty(await Notifications(A));
    }

    public static TheoryData<string> Unmarkable => ["completed", "no achievements", "detected", "not saved"];

    [Theory]
    [MemberData(nameof(Unmarkable))]
    public async Task OnlyAnIncompleteUnmarkedGameWithAchievementsCanBeMarked(string kind)
    {
        switch (kind)
        {
            case "completed":
                await Apply(A, Fetch(("ACH_A", true)));
                break;
            case "no achievements":
                await Apply(A, new AchievementsResult.NoAchievements());
                break;
            case "detected":
                await Apply(A, Fetch(("ACH_A", true)));
                Later(1);
                await Apply(A, Fetch(("ACH_A", true), ("ACH_B", false)));
                break;
        }

        var before = kind == "not saved" ? null : await LoadGame(A);
        Later(1);

        Assert.False(await _service.MarkAsync(A, AppId, Ct));
        if (before is not null)
        {
            var after = await LoadGame(A);
            Assert.Equal((before.LostCompletionSince, false), (after.LostCompletionSince, after.LostCompletionByHand));
        }
    }

    [Fact]
    public async Task AManualMarkSurvivesARefreshAndFiresNothing()
    {
        await Apply(A, Fetch(("ACH_A", true), ("ACH_B", false)));
        var markedAt = Later(1);
        await _service.MarkAsync(A, AppId, Ct);

        Later(1);
        var outcome = await Apply(A, Fetch(("ACH_A", true), ("ACH_B", false), ("ACH_C", false)));

        Assert.DoesNotContain(outcome.Events, e => e is DetectionEvent.LostCompletion or DetectionEvent.CompletionRegained);
        var game = await LoadGame(A);
        Assert.Equal((markedAt.UtcDateTime, true), (game.LostCompletionSince, game.LostCompletionByHand));
    }

    [Fact]
    public async Task ReachingCompletionClearsAManualMarkWithAMessage()
    {
        await Apply(A, Fetch(("ACH_A", true), ("ACH_B", false)));
        await _service.MarkAsync(A, AppId, Ct);

        Later(1);
        await Apply(A, Fetch(("ACH_A", true), ("ACH_B", true)));

        var game = await LoadGame(A);
        Assert.Equal((null, false), (game.LostCompletionSince, game.LostCompletionByHand));
        Assert.Equal(NotificationType.CompletionRegained, Assert.Single(await Notifications(A)).Type);
    }

    [Fact]
    public async Task AManualMarkCanBeRemovedByHand()
    {
        await Apply(A, Fetch(("ACH_A", true), ("ACH_B", false)));
        await _service.MarkAsync(A, AppId, Ct);

        Assert.True(await _service.UnmarkAsync(A, AppId, Ct));

        var game = await LoadGame(A);
        Assert.Equal((null, false), (game.LostCompletionSince, game.LostCompletionByHand));
        Assert.Empty(await Notifications(A));
        Assert.False(await _service.UnmarkAsync(A, AppId, Ct));
    }

    [Fact]
    public async Task ADetectedMarkCannotBeRemovedByHand()
    {
        await Apply(A, Fetch(("ACH_A", true)));
        var lostAt = Later(1);
        await Apply(A, Fetch(("ACH_A", true), ("ACH_B", false)));

        Assert.False(await _service.UnmarkAsync(A, AppId, Ct));

        var game = await LoadGame(A);
        Assert.Equal((lostAt.UtcDateTime, false), (game.LostCompletionSince, game.LostCompletionByHand));
    }

    [Fact]
    public async Task TheMarkBelongsToOneProfile()
    {
        await Apply(A, Fetch(("ACH_A", true), ("ACH_B", false)));
        await Apply(B, Fetch(("ACH_A", true), ("ACH_B", false)));

        await _service.MarkAsync(A, AppId, Ct);
        Later(1);
        await Apply(B, Fetch(("ACH_A", true), ("ACH_B", false), ("ACH_C", false)));

        Assert.True((await LoadGame(A)).LostCompletionByHand);
        var other = await LoadGame(B);
        Assert.Equal((null, false), (other.LostCompletionSince, other.LostCompletionByHand));
        Assert.False(await _service.UnmarkAsync(B, AppId, Ct));
        Assert.True((await LoadGame(A)).LostCompletionByHand);
    }

    [Fact]
    public void OnlyAManualMarkIsRemovable()
    {
        var game = new Game { HasAchievements = true, TotalAchievements = 2, UnlockedAchievements = 1 };
        Assert.True(ManualLostCompletionService.CanMark(game));
        Assert.False(ManualLostCompletionService.CanUnmark(game));

        game.LostCompletionSince = Start.UtcDateTime;
        Assert.False(ManualLostCompletionService.CanMark(game));
        Assert.False(ManualLostCompletionService.CanUnmark(game));

        game.LostCompletionByHand = true;
        Assert.True(ManualLostCompletionService.CanUnmark(game));
    }

    private static AchievementsResult.Achievements Fetch(params (string ApiName, bool Unlocked)[] items) =>
        new([.. items.Select(i => new PlayerAchievement(i.ApiName, i.Unlocked, i.Unlocked ? Start : null, null, null))]);

    private DateTimeOffset Later(int hours) => _clock.Now = _clock.Now.AddHours(hours);

    private Task<DetectionOutcome> Apply(string profileId, AchievementsResult fetched) =>
        _detection.ApplyAsync(profileId, AppId, Name, fetched, cancellationToken: Ct);

    private async Task<Game> LoadGame(string profileId)
    {
        await using var context = _database.Factory.CreateForProfile(profileId);
        return await context.Games.AsNoTracking().SingleAsync(g => g.AppId == AppId, Ct);
    }

    private async Task<List<Notification>> Notifications(string profileId)
    {
        await using var context = _database.Factory.CreateForProfile(profileId);
        return await context.Notifications.AsNoTracking().OrderBy(n => n.Id).ToListAsync(Ct);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
