using ReAchieve.Core.Domain;
using ReAchieve.Core.Refresh;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Tests.Persistence;
using Xunit;

namespace ReAchieve.Tests.Refresh;

public sealed class RefreshLogStoreTests : IDisposable
{
    private static readonly string A = TestDatabase.ProfileA;
    private static readonly string B = TestDatabase.ProfileB;

    private readonly TestDatabase _database = new();
    private readonly ManualTimeProvider _time = new();
    private readonly RefreshLogStore _store;

    public RefreshLogStoreTests()
    {
        _database.AddProfiles(A, B);
        _store = new RefreshLogStore(_database.Factory, _time);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private static RefreshLogResult Result(RefreshOutcome outcome) => new(outcome, 0, 0, 0, []);

    private async Task<long> Run(string profile, RefreshMode mode, RefreshOutcome outcome)
    {
        var id = await _store.StartAsync(profile, mode, Ct);
        _time.Advance(TimeSpan.FromMinutes(1));
        await _store.FinishAsync(profile, id, Result(outcome), Ct);
        return id;
    }

    [Fact]
    public async Task AStartedRefreshIsAStoredRunningRow()
    {
        var id = await _store.StartAsync(A, RefreshMode.Hard, Ct);

        var row = Assert.Single(await _store.ListAsync(A, Ct));
        Assert.Equal((id, RefreshMode.Hard, RefreshOutcome.Running), (row.Id, row.Mode, row.Outcome));
        Assert.Equal(_time.Now, row.StartedAt);
        Assert.Equal(DateTimeKind.Utc, row.StartedAt.Kind);
        Assert.Null(row.FinishedAt);
    }

    [Theory]
    [InlineData(RefreshMode.Hard, RefreshOutcome.Succeeded)]
    [InlineData(RefreshMode.Hard, RefreshOutcome.Aborted)]
    [InlineData(RefreshMode.Soft, RefreshOutcome.Failed)]
    [InlineData(RefreshMode.PerGame, RefreshOutcome.Succeeded)]
    public async Task AFinishedRefreshHasItsOutcomeCountsAndTimes(RefreshMode mode, RefreshOutcome outcome)
    {
        var started = _time.Now;
        var id = await _store.StartAsync(A, mode, Ct);
        _time.Advance(TimeSpan.FromMinutes(3));

        await _store.FinishAsync(
            A, id, new RefreshLogResult(outcome, 12, 3, 2, [new FailedGame(440, "Fake \"game\"\nä"), new FailedGame(10, "")]), Ct);

        var row = Assert.Single(await _store.ListAsync(A, Ct));
        Assert.Equal((mode, outcome), (row.Mode, row.Outcome));
        Assert.Equal((12, 3, 2, 2), (row.GamesChecked, row.GamesChanged, row.GamesFailed, row.Events));
        Assert.Equal((started, started.AddMinutes(3)), (row.StartedAt, row.FinishedAt!.Value));
        Assert.Equal(
            [new FailedGame(440, "Fake \"game\"\nä"), new FailedGame(10, "")], FailedGameList.Decode(row.FailedGames));
    }

    [Fact]
    public async Task ARefreshWithoutFailuresStoresNoFailedList()
    {
        await Run(A, RefreshMode.Hard, RefreshOutcome.Succeeded);

        var row = Assert.Single(await _store.ListAsync(A, Ct));
        Assert.Null(row.FailedGames);
        Assert.Empty(FailedGameList.Decode(row.FailedGames));
    }

    [Fact]
    public async Task TheListIsNewestFirstAndOnlyOfTheNamedProfile()
    {
        var first = await Run(A, RefreshMode.Hard, RefreshOutcome.Succeeded);
        await Run(B, RefreshMode.Hard, RefreshOutcome.Succeeded);
        var second = await Run(A, RefreshMode.Soft, RefreshOutcome.Succeeded);
        var third = await _store.StartAsync(A, RefreshMode.PerGame, Ct);

        Assert.Equal([third, second, first], (await _store.ListAsync(A, Ct)).Select(r => r.Id));
        Assert.Single(await _store.ListAsync(B, Ct));
    }

    [Fact]
    public async Task TheLastSuccessfulHardRefreshIgnoresOtherModesOutcomesAndProfiles()
    {
        Assert.Null(await _store.FindLastSuccessfulHardAsync(A, Ct));

        await Run(A, RefreshMode.Hard, RefreshOutcome.Succeeded);
        var expected = await Run(A, RefreshMode.Hard, RefreshOutcome.Succeeded);
        await Run(A, RefreshMode.Hard, RefreshOutcome.Failed);
        await Run(A, RefreshMode.Hard, RefreshOutcome.Aborted);
        await Run(A, RefreshMode.Soft, RefreshOutcome.Succeeded);
        await Run(A, RefreshMode.PerGame, RefreshOutcome.Succeeded);
        await _store.StartAsync(A, RefreshMode.Hard, Ct);
        await Run(B, RefreshMode.Hard, RefreshOutcome.Succeeded);

        Assert.Equal(expected, (await _store.FindLastSuccessfulHardAsync(A, Ct))?.Id);
    }

    [Fact]
    public async Task ARunCannotBeFinishedTwiceOrByAnotherProfileOrAsRunning()
    {
        var id = await _store.StartAsync(A, RefreshMode.Hard, Ct);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _store.FinishAsync(B, id, Result(RefreshOutcome.Succeeded), Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.FinishAsync(A, id, Result(RefreshOutcome.Running), Ct));
        Assert.Equal(RefreshOutcome.Running, Assert.Single(await _store.ListAsync(A, Ct)).Outcome);

        await _store.FinishAsync(A, id, Result(RefreshOutcome.Aborted), Ct);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _store.FinishAsync(A, id, Result(RefreshOutcome.Succeeded), Ct));
        Assert.Equal(RefreshOutcome.Aborted, Assert.Single(await _store.ListAsync(A, Ct)).Outcome);
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

        public DateTime Now => _now.UtcDateTime;

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
