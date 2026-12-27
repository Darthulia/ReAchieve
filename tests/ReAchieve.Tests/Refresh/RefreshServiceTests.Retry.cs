using ReAchieve.Core.Domain;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Steam;
using Xunit;

namespace ReAchieve.Tests.Refresh;

/// <summary>"Retry failed games" (#156).</summary>
public sealed partial class RefreshServiceTests
{
    [Fact]
    public async Task ARetryFetchesOnlyTheFailedGamesAndSavesANewOneAsABaseline()
    {
        await Service().RunHardAsync(A, Ct);
        Assert.Equal([new RetryGame(Broken, "Broken", false)], await Retries());
        _steam.Results[Broken] = Fetch(("ACH_A", false));
        _steam.Fetches.Clear();
        _clock.Now = Start.AddHours(1);

        var summary = await Service().RunRetryAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Succeeded, summary.Outcome);
        Assert.Equal((1, 0, 0), (summary.GamesChecked, summary.GamesChanged, summary.Events));
        Assert.Equal([Broken], _steam.Fetches);
        Assert.True((await Games(A)).ContainsKey(Broken));
        Assert.Empty(await Retries());
        Assert.Equal(RefreshMode.Retry, (await _log.ListAsync(A, Ct))[0].Mode);
        Assert.Equal(Start.UtcDateTime, (await _log.FindLastSuccessfulHardAsync(A, Ct))!.StartedAt);
        Assert.Equal(RefreshMode.Retry, _progress.Current.LastResult!.Mode);
    }

    [Fact]
    public async Task ARetryRunsDetectionForASavedGame()
    {
        _steam.Results[Broken] = Fetch(("ACH_A", true));
        await Service().RunHardAsync(A, Ct);
        _steam.Results[Broken] = new AchievementsResult.Failed("Steam returned HTTP 500 after retries.", 500);
        _clock.Now = Start.AddHours(1);
        await Service().RunHardAsync(A, Ct);
        Assert.Equal([new RetryGame(Broken, "Broken", true)], await Retries());
        _steam.Results[Broken] = Fetch(("ACH_A", true), ("ACH_NEW", false));
        _clock.Now = Start.AddHours(2);

        var summary = await Service().RunRetryAsync(A, Ct);

        Assert.Equal((1, 2), (summary.GamesChanged, summary.Events));
        Assert.NotNull((await Games(A))[Broken].LostCompletionSince);
    }

    [Fact]
    public async Task AGameThatFailsAgainStaysUntilItSucceeds()
    {
        _steam.Results[Incomplete] = new AchievementsResult.Failed("Steam returned HTTP 500 after retries.", 500);
        await Service().RunHardAsync(A, Ct);
        _steam.Results[Incomplete] = Fetch(("ACH_A", true));
        _clock.Now = Start.AddHours(1);

        await Service().RunRetryAsync(A, Ct);

        Assert.Equal([new RetryGame(Broken, "Broken", false)], await Retries());
    }

    [Fact]
    public async Task ALaterSuccessfulHardRefreshLeavesNothingToRetry()
    {
        await Service().RunHardAsync(A, Ct);
        _steam.Results[Broken] = Fetch(("ACH_A", true));
        _clock.Now = Start.AddHours(1);
        await Service().RunHardAsync(A, Ct);
        var calls = _steam.OwnedCalls;

        var summary = await Service().RunRetryAsync(A, Ct);

        Assert.False(summary.Started);
        Assert.Equal(RefreshService.NothingToRetry, summary.Message);
        Assert.Equal(calls, _steam.OwnedCalls);
        Assert.Equal(2, (await _log.ListAsync(A, Ct)).Count);
    }

    [Fact]
    public async Task ARetryIsRefusedWhileABulkRefreshRuns()
    {
        await Service().RunHardAsync(A, Ct);
        using var held = _coordinator.TryStartBulk(RefreshMode.Soft).Lease;

        var summary = await Service().RunRetryAsync(A, Ct);

        Assert.False(summary.Started);
        Assert.Equal("A soft refresh is already running.", summary.Message);
    }

    [Fact]
    public async Task ARetryDoesNotFetchAGameSteamNoLongerLists()
    {
        await Service().RunHardAsync(A, Ct);
        _steam.Owned.RemoveAll(g => g.AppId == Broken);
        _steam.Fetches.Clear();

        var summary = await Service().RunRetryAsync(A, Ct);

        Assert.Equal(0, summary.GamesChecked);
        Assert.Empty(_steam.Fetches);
    }

    [Fact]
    public async Task ARefusedUnsavedGameIsNotLinkedFromTheMessage()
    {
        await Service().RunHardAsync(A, Ct);
        _steam.Results[Broken] = new AchievementsResult.AuthorizationFailed("Steam refused (HTTP 403).", 403);

        var summary = await Service().RunRetryAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        var message = Assert.Single(
            await _notifications.ListAsync(A, Ct), n => n.Type == NotificationType.RefreshFailed);
        Assert.Null(message.AppId);
    }

    private Task<IReadOnlyList<RetryGame>> Retries() => new RetryList(_log, _games).ListAsync(A, Ct);
}
