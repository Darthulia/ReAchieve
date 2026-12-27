using Microsoft.Extensions.Logging.Abstractions;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Refresh;
using ReAchieve.Web.ViewModels;
using Xunit;

namespace ReAchieve.Tests.Web;

public class RefreshViewModelTests
{
    private static readonly string ProfileA = "7656119" + new string('1', 10);

    private readonly RefreshProgressService _progress = new();
    private readonly FakeRefresh _refresh = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RefreshViewModel ViewModel(bool noProfile = false) => new(
        _refresh,
        _progress,
        new FakeActiveProfile(noProfile ? null : ProfileA),
        NullLogger<RefreshViewModel>.Instance);

    [Fact]
    public void Idle_NothingIsShown()
    {
        using var viewModel = ViewModel();
        viewModel.Watch();

        Assert.False(viewModel.IsRunning);
        Assert.Null(viewModel.ProgressText);
        Assert.Null(viewModel.ResultText);
        Assert.Null(viewModel.Message);
    }

    [Fact]
    public async Task ARetryIsStarted()
    {
        using var viewModel = ViewModel();

        await viewModel.StartAsync(RefreshMode.Retry);

        Assert.Equal([(RefreshMode.Retry, ProfileA)], _refresh.Calls);
    }

    [Fact]
    public void ProgressIsMappedAsItChanges()
    {
        using var viewModel = ViewModel();
        viewModel.Watch();
        var changes = 0;
        viewModel.Changed += () => changes++;

        using var run = _progress.Start(RefreshMode.Hard);
        Assert.True(viewModel.IsRunning);
        Assert.Equal("Hard refresh: reading the list of games", viewModel.ProgressText);

        run.SetTotal(10);
        run.GameStarted("Fake game");
        run.GameFinished(failed: false);
        run.GameFinished(failed: true);

        Assert.Equal("Hard refresh: 2 of 10 games, 1 could not be checked", viewModel.ProgressText);
        Assert.Equal(2, viewModel.Done);
        Assert.Equal(10, viewModel.Total);
        Assert.Equal("Fake game", viewModel.CurrentGame);
        Assert.Equal(5, changes);
    }

    [Fact]
    public void AFinishedRunIsSummarisedAndAnnouncedOnce()
    {
        using var viewModel = ViewModel();
        var finished = 0;
        viewModel.Finished += () => finished++;
        viewModel.Watch();

        using var run = _progress.Start(RefreshMode.Soft);
        run.SetTotal(3);
        run.GameFinished(failed: false);
        run.GameFinished(failed: false);
        run.GameFinished(failed: false);
        run.Finish(RefreshOutcome.Succeeded);

        Assert.False(viewModel.IsRunning);
        Assert.Null(viewModel.ProgressText);
        Assert.Equal("Soft refresh finished: 3 games checked, 0 could not be checked.", viewModel.ResultText);
        Assert.False(viewModel.ResultIsError);
        Assert.Equal(1, finished);
    }

    [Theory]
    [InlineData(RefreshOutcome.Aborted, "Hard refresh stopped. Why.", true)]
    [InlineData(RefreshOutcome.Failed, "Hard refresh failed. Why.", true)]
    [InlineData(RefreshOutcome.Cancelled, "Hard refresh was cancelled. Why.", false)]
    public void AnUnsuccessfulRunShowsItsReason(RefreshOutcome outcome, string expected, bool isError)
    {
        using var viewModel = ViewModel();
        viewModel.Watch();

        using var run = _progress.Start(RefreshMode.Hard);
        run.Finish(outcome, "Why.");

        Assert.Equal(expected, viewModel.ResultText);
        Assert.Equal(isError, viewModel.ResultIsError);
    }

    [Theory]
    [InlineData(RefreshMode.Hard)]
    [InlineData(RefreshMode.Soft)]
    public async Task StartingRunsThatModeForTheActiveProfile(RefreshMode mode)
    {
        using var viewModel = ViewModel();

        await viewModel.StartAsync(mode);

        Assert.Equal([(mode, ProfileA)], _refresh.Calls);
        Assert.Null(viewModel.Message);
    }

    [Fact]
    public async Task ARefusalShowsItsMessage_AndItGoesWhenTheRunningRefreshEnds()
    {
        _refresh.Summary = new(false, RefreshOutcome.Aborted, "A hard refresh is already running.", 0, 0, 0, []);
        using var viewModel = ViewModel();
        viewModel.Watch();
        using var run = _progress.Start(RefreshMode.Hard);

        await viewModel.StartAsync(RefreshMode.Soft);
        Assert.Equal("A hard refresh is already running.", viewModel.Message);

        run.Finish(RefreshOutcome.Succeeded);
        Assert.Null(viewModel.Message);
    }

    [Fact]
    public async Task WithoutAProfileNothingIsStarted()
    {
        using var viewModel = ViewModel(noProfile: true);

        await viewModel.StartAsync(RefreshMode.Hard);

        Assert.Empty(_refresh.Calls);
        Assert.Equal(RefreshViewModel.NoProfileMessage, viewModel.Message);
    }

    [Fact]
    public async Task AnUnexpectedErrorBecomesAPlainMessage()
    {
        _refresh.Error = new InvalidOperationException("internal detail");
        using var viewModel = ViewModel();

        await viewModel.StartAsync(RefreshMode.Hard);

        Assert.Equal(RefreshViewModel.ErrorMessage, viewModel.Message);
    }

    [Fact]
    public async Task TheRefreshRunsOffTheCallersContextAndLeavingThePageDoesNotCancelIt()
    {
        _refresh.Gate = new TaskCompletionSource();
        var viewModel = ViewModel();

        var pending = viewModel.StartAsync(RefreshMode.Hard);
        await _refresh.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        viewModel.Dispose();

        Assert.False(pending.IsCompleted);
        Assert.False(_refresh.Token.CanBeCanceled);
        Assert.True(_refresh.OffContext);
        _refresh.Gate.SetResult();
        await pending;
    }

    [Fact]
    public void DisposingStopsTheUpdates()
    {
        var viewModel = ViewModel();
        viewModel.Watch();
        var changes = 0;
        viewModel.Changed += () => changes++;

        viewModel.Dispose();
        using var run = _progress.Start(RefreshMode.Hard);

        Assert.Equal(0, changes);
        Assert.False(viewModel.IsRunning);
    }

    private sealed class FakeActiveProfile(string? profileId) : IActiveProfile
    {
        public string? ProfileId { get; } = profileId;
    }

    private sealed class FakeRefresh : IRefreshService
    {
        public List<(RefreshMode Mode, string ProfileId)> Calls { get; } = [];

        public RefreshSummary Summary { get; set; } = new(true, RefreshOutcome.Succeeded, null, 0, 0, 0, []);

        public Exception? Error { get; set; }

        public TaskCompletionSource? Gate { get; set; }

        public TaskCompletionSource Entered { get; } = new();

        public CancellationToken Token { get; private set; }

        public bool OffContext { get; private set; }

        public Task<RefreshSummary> RunHardAsync(string profileId, CancellationToken cancellationToken = default) =>
            Run(RefreshMode.Hard, profileId, cancellationToken);

        public Task<RefreshSummary> RunSoftAsync(string profileId, CancellationToken cancellationToken = default) =>
            Run(RefreshMode.Soft, profileId, cancellationToken);

        public Task<RefreshSummary> RunRetryAsync(string profileId, CancellationToken cancellationToken = default) =>
            Run(RefreshMode.Retry, profileId, cancellationToken);

        public Task<RefreshSummary> RunDailyAsync(
            string profileId, bool failureAlreadyReported, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RefreshSummary> RunGameAsync(
            string profileId, int appId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        private async Task<RefreshSummary> Run(RefreshMode mode, string profileId, CancellationToken token)
        {
            Calls.Add((mode, profileId));
            Token = token;
            OffContext = Thread.CurrentThread.IsThreadPoolThread && SynchronizationContext.Current is null;
            Entered.TrySetResult();
            if (Gate is not null)
            {
                await Gate.Task;
            }

            return Error is null ? Summary : throw Error;
        }
    }
}
