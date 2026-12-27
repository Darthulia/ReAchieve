using ReAchieve.Core.Domain;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Stores;
using ReAchieve.Web.ViewModels;
using Xunit;

namespace ReAchieve.Tests.Web;

public class RefreshHistoryViewModelTests
{
    private static readonly string ProfileA = "7656119" + new string('1', 10);

    private readonly FakeRefreshLog _log = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NoProfileSelected_QueriesNothing()
    {
        var viewModel = Create(null);

        await viewModel.LoadAsync(Ct);

        Assert.True(viewModel.IsLoaded);
        Assert.False(viewModel.HasProfile);
        Assert.Empty(viewModel.PageRows);
        Assert.Equal(0, _log.Calls);
    }

    [Fact]
    public async Task ARowCarriesModeTimesCountsOutcomeAndFailedGames()
    {
        var started = new DateTime(2026, 1, 2, 3, 4, 0, DateTimeKind.Utc);
        var finished = started.AddMinutes(5);
        var viewModel = await Loaded(new RefreshLog
        {
            Id = 7,
            Mode = RefreshMode.PerGame,
            Outcome = RefreshOutcome.Succeeded,
            StartedAt = started,
            FinishedAt = finished,
            GamesChecked = 4,
            GamesChanged = 3,
            GamesFailed = 1,
            Events = 2,
            FailedGames = FailedGameList.Encode([new FailedGame(10, "Broken")]),
        });

        var row = Assert.Single(viewModel.PageRows);

        Assert.Equal(7, row.Id);
        Assert.Equal("Single game", row.Mode);
        Assert.Equal("Succeeded", row.Outcome);
        Assert.Equal(LocalTime(started), row.Started);
        Assert.Equal(LocalTime(finished), row.Finished);
        Assert.Equal((4, 3, 1, 2), (row.Checked, row.Changed, row.Failed, row.Events));
        Assert.Equal([new RetryGame(10, "Broken", false)], row.FailedGames);
    }

    [Fact]
    public async Task ARunningRowHasNoEndTime()
    {
        var viewModel = await Loaded(new RefreshLog { Mode = RefreshMode.Hard, Outcome = RefreshOutcome.Running });

        var row = Assert.Single(viewModel.PageRows);

        Assert.Null(row.Finished);
        Assert.Empty(row.FailedGames);
    }

    [Fact]
    public async Task RowsKeepTheStoreOrderAndArePaged()
    {
        var rows = Enumerable.Range(1, RefreshHistoryViewModel.PageSize + 1).Reverse()
            .Select(i => new RefreshLog { Id = i, Outcome = RefreshOutcome.Succeeded });

        var viewModel = await Loaded([.. rows]);

        Assert.Equal(2, viewModel.PageCount);
        Assert.Equal(RefreshHistoryViewModel.PageSize + 1, viewModel.PageRows[0].Id);
        viewModel.Page++;
        Assert.Equal(1, Assert.Single(viewModel.PageRows).Id);
    }

    [Fact]
    public async Task OnlySavedFailedGamesCanBeLinkedTo()
    {
        var viewModel = await Loaded(new RefreshLog
        {
            Mode = RefreshMode.Hard,
            Outcome = RefreshOutcome.Succeeded,
            FailedGames = FailedGameList.Encode([new FailedGame(20, "Saved"), new FailedGame(30, "New")]),
        });

        RetryGame[] expected = [new(20, "Saved", true), new(30, "New", false)];
        Assert.Equal(expected, viewModel.Retryable);
        Assert.Equal(expected, Assert.Single(viewModel.PageRows).FailedGames);
    }

    private RefreshHistoryViewModel Create(string? profileId)
    {
        var games = new FakeSavedGames(20);
        return new(_log, games, new RetryList(_log, games), new FakeProfileSelection(profileId));
    }

    private static string LocalTime(DateTime utc) => ReAchieve.Web.Presentation.LocalTime.Show(utc);

    private async Task<RefreshHistoryViewModel> Loaded(params RefreshLog[] rows)
    {
        _log.Rows = rows;
        var viewModel = Create(ProfileA);
        await viewModel.LoadAsync(Ct);
        return viewModel;
    }

    private sealed class FakeRefreshLog : IRefreshLogStore
    {
        public IReadOnlyList<RefreshLog> Rows { get; set; } = [];

        public int Calls { get; private set; }

        public Task<IReadOnlyList<RefreshLog>> ListAsync(string profileId, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(Rows);
        }

        public Task<long> StartAsync(string profileId, RefreshMode mode, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task FinishAsync(
            string profileId, long refreshId, RefreshLogResult result, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RefreshLog?> FindLastSuccessfulHardAsync(string profileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RefreshLog?> FindLastFinishedHardAsync(string profileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
