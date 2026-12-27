using ReAchieve.Core.Domain;
using ReAchieve.Core.Steam;
using Xunit;

namespace ReAchieve.Tests.Refresh;

// The engine's side of the daily job (#26).
public sealed partial class RefreshServiceTests
{
    [Fact]
    public async Task ADailyRefreshIsAHardRefresh()
    {
        var summary = await Service().RunDailyAsync(A, failureAlreadyReported: false, Ct);

        Assert.Equal(RefreshOutcome.Succeeded, summary.Outcome);
        Assert.Equal(RefreshMode.Hard, Assert.Single(await _log.ListAsync(A, Ct)).Mode);
        Assert.Equal(NotificationType.RefreshFinished, Assert.Single(await _notifications.ListAsync(A, Ct)).Type);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task ADailyRefreshReportsAFailureOnlyWhenItIsNotReportedYet(bool alreadyReported, int messages)
    {
        _steam.OnOwned = () => throw new SteamPrivateProfileException();

        var summary = await Service().RunDailyAsync(A, alreadyReported, Ct);

        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        Assert.NotNull(summary.Message);
        Assert.Equal(messages, (await _notifications.ListAsync(A, Ct)).Count);
        Assert.Equal(RefreshOutcome.Aborted, Assert.Single(await _log.ListAsync(A, Ct)).Outcome);
    }

    [Fact]
    public async Task AQuietRetryThatSucceedsStillSaysItFinished()
    {
        var summary = await Service().RunDailyAsync(A, failureAlreadyReported: true, Ct);

        Assert.Equal(RefreshOutcome.Succeeded, summary.Outcome);
        Assert.Equal(NotificationType.RefreshFinished, Assert.Single(await _notifications.ListAsync(A, Ct)).Type);
    }

    [Fact]
    public async Task ACancelledRefreshIsLoggedAsCancelled()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _steam.OnFetch = _ => cancel.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Service().RunDailyAsync(A, failureAlreadyReported: false, cancel.Token));

        Assert.Equal(RefreshOutcome.Cancelled, Assert.Single(await _log.ListAsync(A, Ct)).Outcome);
        Assert.Empty(await _notifications.ListAsync(A, Ct));
    }
}
