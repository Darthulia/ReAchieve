using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Steam;
using Xunit;

namespace ReAchieve.Tests.Refresh;

/// <summary>The soft refresh and the per-game refresh (#22, SPEC 5.3 modes 2 and 3).</summary>
public sealed partial class RefreshServiceTests
{
    [Fact]
    public async Task ASoftRefreshFetchesOnlyIncompleteGamesAndRegainsCompletion()
    {
        await LoseCompletion();
        _steam.Results[Complete] = Fetch(("ACH_A", true), ("ACH_NEW", true));
        _steam.Results[Broken] = Fetch(("ACH_A", false));
        PlayMore(Complete);
        PlayMore(Incomplete);
        _steam.Fetches.Clear();

        var summary = await Service().RunSoftAsync(A, Ct);

        // Broken is completed, NoAchievements has none: neither is touched.
        Assert.Equal([Complete, Incomplete], _steam.Fetches.Order().ToArray());
        Assert.Equal((RefreshOutcome.Succeeded, 2, 1, 1),
            (summary.Outcome, summary.GamesChecked, summary.GamesChanged, summary.Events));
        var games = await Games(A);
        Assert.Null(games[Complete].LostCompletionSince);
        Assert.Equal((1, 1), (games[Broken].TotalAchievements, games[Broken].UnlockedAchievements));
        var types = (await _notifications.ListAsync(A, Ct)).Select(n => n.Type).ToList();
        Assert.Single(types, NotificationType.CompletionRegained);
        var row = (await _log.ListAsync(A, Ct))[0];
        Assert.Equal((RefreshMode.Soft, RefreshOutcome.Succeeded, 2), (row.Mode, row.Outcome, row.GamesChecked));
        Assert.Equal(RefreshMode.Soft, _progress.Current.LastResult!.Mode);
    }

    [Fact]
    public async Task ASoftRefreshIsNotAFullCheckAndUsesTheSavedSettings()
    {
        await Seed();
        var full = await _log.FindLastSuccessfulHardAsync(A, Ct);
        _requests.Applied.Clear();
        _clock.Now = Start.AddDays(1);
        _steam.Owned[0] = _steam.Owned[0] with { Playtime = TimeSpan.FromMinutes(999) };
        _steam.Owned[1] = _steam.Owned[1] with { Playtime = TimeSpan.FromMinutes(7) };

        var summary = await Service().RunSoftAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Succeeded, summary.Outcome);
        Assert.Single(_requests.Applied);

        // Playtime too: a completed game is not touched.
        Assert.Equal(100, (await Games(A))[Complete].PlaytimeMinutes);
        Assert.Equal(7, (await Games(A))[Incomplete].PlaytimeMinutes);
        Assert.Equal(full!.Id, (await _log.FindLastSuccessfulHardAsync(A, Ct))!.Id);
    }

    [Fact]
    public async Task ASoftRefreshReadsOnlyTheNamedProfilesGames()
    {
        await Seed();
        _steam.Fetches.Clear();

        var summary = await Service().RunSoftAsync(B, Ct);

        Assert.Equal((RefreshOutcome.Succeeded, 0), (summary.Outcome, summary.GamesChecked));
        Assert.Empty(_steam.Fetches);
    }

    [Fact]
    public async Task ASoftRefreshSkipsAGameNoLongerListed()
    {
        await Seed();
        _steam.Owned.RemoveAll(g => g.AppId == Incomplete);
        _steam.Fetches.Clear();

        var summary = await Service().RunSoftAsync(A, Ct);

        Assert.Equal((RefreshOutcome.Succeeded, 0), (summary.Outcome, summary.GamesChecked));
        Assert.Empty(_steam.Fetches);
    }

    [Theory]
    [MemberData(nameof(AbortingOwnedListFailures))]
    public async Task ASoftRefreshAbortsOnARefusedOrPrivateOwnedList(Exception error, string phrase)
    {
        await Seed();
        ChangeEverything();
        var before = _database.Dump();
        _steam.OnOwned = () => throw error;

        var summary = await Service().RunSoftAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        Assert.Equal(before, _database.Dump());
        Assert.Contains(phrase, (await SingleFailureMessage(summary)).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASoftRefreshAbortsWhenARefusalTurnsOutToBeTheKey()
    {
        await Seed();
        ChangeEverything();
        _steam.Results[Incomplete] = Refusal(403);
        FailTheOwnedListFromTheRecheck(new SteamAuthorizationException("Steam rejected the API key.", 403));
        var before = _database.Dump();

        var summary = await Service().RunSoftAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        Assert.Equal(before, _database.Dump());
        await SingleFailureMessage(summary);
    }

    [Fact]
    public async Task ASoftRefreshAppliesTheSanityCheck()
    {
        await Seed();
        _steam.Owned.RemoveRange(1, _steam.Owned.Count - 1);
        _steam.Fetches.Clear();

        var summary = await Service().RunSoftAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        Assert.Empty(_steam.Fetches);
    }

    [Fact]
    public async Task ASoftRefreshIsRefusedWhileAnotherBulkRefreshRuns()
    {
        using var held = _coordinator.TryStartBulk(RefreshMode.Hard).Lease;

        var summary = await Service().RunSoftAsync(A, Ct);

        Assert.False(summary.Started);
        Assert.Equal("A hard refresh is already running.", summary.Message);
        Assert.Equal(0, _steam.OwnedCalls);
    }

    [Fact]
    public async Task APerGameRefreshDetectsLostCompletion()
    {
        await Seed();
        ChangeEverything();
        _steam.Fetches.Clear();
        _requests.Applied.Clear();
        var ownedCalls = _steam.OwnedCalls;

        var summary = await Service().RunGameAsync(A, Complete, Ct);

        Assert.Equal((true, RefreshOutcome.Succeeded, 1, 1),
            (summary.Started, summary.Outcome, summary.GamesChecked, summary.GamesChanged));
        Assert.Equal([Complete], _steam.Fetches);
        Assert.Equal(ownedCalls + 1, _steam.OwnedCalls);
        Assert.Single(_requests.Applied);
        Assert.NotNull((await Games(A))[Complete].LostCompletionSince);
        Assert.Equal(1, (await Games(A))[Incomplete].UnlockedAchievements);
        var types = (await _notifications.ListAsync(A, Ct)).Select(n => n.Type).ToList();
        Assert.Single(types, NotificationType.LostCompletion);
        Assert.Single(types, NotificationType.RefreshFinished);
        var row = (await _log.ListAsync(A, Ct))[0];
        Assert.Equal((RefreshMode.PerGame, RefreshOutcome.Succeeded, 1, summary.Events),
            (row.Mode, row.Outcome, row.GamesChecked, row.Events));
        Assert.True(_coordinator.TryStartGame(A, Complete).Started);
    }

    [Fact]
    public async Task APerGameRefreshDetectsAchievementsGainedByANoAchievementGame()
    {
        await Seed();
        _steam.Results[NoAchievements] = Fetch(("ACH_Z", false));

        var summary = await Service().RunGameAsync(A, NoAchievements, Ct);

        Assert.Equal((RefreshOutcome.Succeeded, 1), (summary.Outcome, summary.Events));
        Assert.True((await Games(A))[NoAchievements].HasAchievements);
        Assert.Single(
            await _notifications.ListAsync(A, Ct),
            n => n.Type == NotificationType.NoAchievementGameGainedAchievements);
    }

    [Fact]
    public async Task APerGameRefreshIsRefusedWhileTheGameIsBeingProcessed()
    {
        await Seed();
        _steam.Fetches.Clear();
        using var held = _coordinator.TryStartGame(A, Complete).Lease;

        var summary = await Service().RunGameAsync(A, Complete, Ct);

        Assert.False(summary.Started);
        Assert.Equal("This game is already being refreshed.", summary.Message);
        Assert.Empty(_steam.Fetches);
        Assert.Single(await _log.ListAsync(A, Ct));
    }

    [Fact]
    public async Task APerGameRefreshMayRunBesideABulkRefreshAndIsCounted()
    {
        await Seed();
        using var bulk = _coordinator.TryStartBulk(RefreshMode.Hard).Lease;

        var summary = await Service().RunGameAsync(A, Complete, Ct);

        Assert.Equal(RefreshOutcome.Succeeded, summary.Outcome);
        Assert.Equal(1, _coordinator.PerGameRefreshCount(A, Complete));
    }

    [Fact]
    public async Task APerGameRefreshOfAGameNotSavedForTheProfileDoesNothing()
    {
        await Seed();
        _steam.Fetches.Clear();

        var summary = await Service().RunGameAsync(B, Complete, Ct);

        Assert.False(summary.Started);
        Assert.Contains("not saved", summary.Message, StringComparison.Ordinal);
        Assert.Empty(_steam.Fetches);
        Assert.Empty(await _log.ListAsync(B, Ct));
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task APerGameRefusalWithAWorkingOwnedListFailsOnlyThisRefresh(int status)
    {
        await Seed();
        ChangeEverything();
        _steam.Results[Complete] = Refusal(status);
        var ownedCalls = _steam.OwnedCalls;
        var before = _database.Dump();

        var summary = await Service().RunGameAsync(A, Complete, Ct);

        Assert.Equal(RefreshOutcome.Failed, summary.Outcome);
        Assert.Equal([new FailedGame(Complete, "Complete")], summary.FailedGames);
        Assert.Equal(ownedCalls + 1, _steam.OwnedCalls);
        Assert.Equal(before, _database.Dump());
        var message = await SingleFailureMessage(summary);
        Assert.Equal(Complete, message.AppId);
        Assert.Contains("still work", message.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APerGameRefreshOfAGameNoLongerListedSavesNothing()
    {
        await Seed();

        // What Steam might answer for a game gone from the account: everything locked. It must not be believed (D6).
        _steam.Results[Complete] = Fetch(("ACH_A", false));
        _steam.Owned.RemoveAll(g => g.AppId == Complete);
        _steam.Fetches.Clear();
        var before = _database.Dump();

        var summary = await Service().RunGameAsync(A, Complete, Ct);

        Assert.Equal((true, RefreshOutcome.Failed, 1, 0, 0),
            (summary.Started, summary.Outcome, summary.GamesChecked, summary.GamesChanged, summary.Events));
        Assert.Equal([new FailedGame(Complete, "Complete")], summary.FailedGames);
        Assert.Empty(_steam.Fetches);
        Assert.Equal(before, _database.Dump());
        var message = await SingleFailureMessage(summary);
        Assert.Equal(Complete, message.AppId);
        Assert.Contains("not in the list", message.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(
            await _notifications.ListAsync(A, Ct), n => n.Type == NotificationType.LostCompletion);
        var row = (await _log.ListAsync(A, Ct))[0];
        Assert.Equal((RefreshMode.PerGame, RefreshOutcome.Failed, 1, 0),
            (row.Mode, row.Outcome, row.GamesFailed, row.Events));
        Assert.Single(_diagnostics.Failed, f => f.AppId == Complete);
        Assert.True(_coordinator.TryStartGame(A, Complete).Started);
    }

    [Theory]
    [MemberData(nameof(AbortingOwnedListFailures))]
    public async Task APerGameRefreshAbortsOnARefusedOrPrivateOwnedList(Exception error, string phrase)
    {
        await Seed();
        ChangeEverything();
        _steam.Fetches.Clear();
        _steam.OnOwned = () => throw error;
        var before = _database.Dump();

        var summary = await Service().RunGameAsync(A, Complete, Ct);

        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        Assert.Empty(_steam.Fetches);
        Assert.Equal(before, _database.Dump());
        var message = await SingleFailureMessage(summary);
        Assert.Equal(Complete, message.AppId);
        Assert.Contains(phrase, message.Text, StringComparison.Ordinal);
        Assert.Equal(RefreshOutcome.Aborted, (await _log.ListAsync(A, Ct))[0].Outcome);
    }

    [Fact]
    public async Task APerGameRefreshWhoseOwnedListCannotBeReadIsAFailure()
    {
        await Seed();
        ChangeEverything();
        _steam.Fetches.Clear();
        _steam.OnOwned = () => throw new SteamApiException("Steam returned HTTP 500.", 500);
        var before = _database.Dump();

        var summary = await Service().RunGameAsync(A, Complete, Ct);

        Assert.Equal(RefreshOutcome.Failed, summary.Outcome);
        Assert.StartsWith("Steam returned HTTP 500.", summary.Message, StringComparison.Ordinal);
        Assert.Empty(_steam.Fetches);
        Assert.Equal(before, _database.Dump());
    }

    [Fact]
    public async Task APerGameFetchFailureLeavesTheGameUnknown()
    {
        await Seed();
        _steam.Results[Complete] = new AchievementsResult.Failed("The request to Steam timed out.");
        var before = _database.Dump();

        var summary = await Service().RunGameAsync(A, Complete, Ct);

        Assert.Equal((RefreshOutcome.Failed, 0), (summary.Outcome, summary.Events));
        Assert.Equal(before, _database.Dump());
        Assert.Contains("timed out", (await SingleFailureMessage(summary)).Text, StringComparison.Ordinal);
        Assert.Equal(Complete, Assert.Single(_diagnostics.Failed).AppId);
    }

    [Fact]
    public async Task APerGameAnswerWithoutAchievementsForAGameThatHadSomeIsUnknown()
    {
        await Seed();
        _steam.Results[Complete] = new AchievementsResult.NoAchievements();
        var before = _database.Dump();

        var summary = await Service().RunGameAsync(A, Complete, Ct);

        Assert.Equal(RefreshOutcome.Failed, summary.Outcome);
        Assert.Equal(before, _database.Dump());
        await SingleFailureMessage(summary);
    }

    [Fact]
    public async Task APerGameSaveFailureBlamesSaving()
    {
        await Seed();
        ChangeEverything();

        var summary = await Service(new HookedStore(_games, failEverySave: true)).RunGameAsync(A, Complete, Ct);

        Assert.Equal(RefreshOutcome.Failed, summary.Outcome);
        Assert.Contains("saving", (await SingleFailureMessage(summary)).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancellingAPerGameRefreshRecordsItAsCancelledAndFreesTheGame()
    {
        await Seed();
        ChangeEverything();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _steam.OnFetch = _ => cancel.Cancel();
        var games = (await Games(A))[Complete];

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Service().RunGameAsync(A, Complete, cancel.Token));

        Assert.Equal(games.LastCheckedAt, (await Games(A))[Complete].LastCheckedAt);
        Assert.Equal(RefreshOutcome.Cancelled, (await _log.ListAsync(A, Ct))[0].Outcome);
        Assert.True(_coordinator.TryStartGame(A, Complete).Started);
    }

    [Fact]
    public async Task APerGameRefreshRejectsAProfileIdThatIsNotASteamId() =>
        await Assert.ThrowsAsync<ArgumentException>(() => Service().RunGameAsync("someone", Complete, Ct));

    private void PlayMore(int appId)
    {
        var index = _steam.Owned.FindIndex(g => g.AppId == appId);
        _steam.Owned[index] = _steam.Owned[index] with { Playtime = _steam.Owned[index].Playtime + TimeSpan.FromMinutes(30) };
    }

    // The soft refresh rule (#160): an incomplete game is fetched only when its playtime changed.
    [Fact]
    public async Task ASoftRefreshSkipsAnIncompleteGameWhosePlaytimeIsUnchanged()
    {
        await LoseCompletion();
        PlayMore(Incomplete);
        _steam.Fetches.Clear();

        var summary = await Service().RunSoftAsync(A, Ct);

        Assert.Equal([Incomplete], _steam.Fetches);
        Assert.Equal((RefreshOutcome.Succeeded, 1, 1, 0), (summary.Outcome, summary.GamesChecked, summary.GamesSkipped, summary.FailedGames.Count));
        var row = (await _log.ListAsync(A, Ct))[0];
        Assert.Equal((1, 1), (row.GamesChecked, row.GamesSkipped));
        var result = _progress.Current.LastResult!;
        Assert.Equal((1, 1, 1), (result.Done, result.Total, result.Skipped));
        Assert.Contains("1 skipped", (await _notifications.ListAsync(A, Ct)).First(n => n.Type == NotificationType.RefreshFinished).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASoftRefreshFetchesAGameWhoseSavedPlaytimeIsUnknown()
    {
        await Seed();
        await using (var context = _database.Factory.CreateForProfile(A))
        {
            await context.Games.ExecuteUpdateAsync(s => s.SetProperty(g => g.PlaytimeAtFetchMinutes, (int?)null), Ct);
        }

        _steam.Fetches.Clear();
        var summary = await Service().RunSoftAsync(A, Ct);

        Assert.Equal([Incomplete], _steam.Fetches);
        Assert.Equal(0, summary.GamesSkipped);
    }

    [Fact]
    public async Task ASoftRefreshDoesNotOverwriteTheSavedPlaytimeOfASkippedGameAndSavesItForAFetchedOne()
    {
        await Seed();
        var saved = (await Games(A))[Incomplete].PlaytimeAtFetchMinutes;
        Assert.Equal(0, saved);

        // Unchanged: skipped, value kept. Changed: fetched, value moves to the new playtime.
        await Service().RunSoftAsync(A, Ct);
        Assert.Equal(0, (await Games(A))[Incomplete].PlaytimeAtFetchMinutes);

        PlayMore(Incomplete);
        await Service().RunSoftAsync(A, Ct);
        Assert.Equal(30, (await Games(A))[Incomplete].PlaytimeAtFetchMinutes);
        _steam.Fetches.Clear();
        await Service().RunSoftAsync(A, Ct);
        Assert.Empty(_steam.Fetches);
    }

    [Fact]
    public async Task AFailedFetchKeepsTheSavedPlaytimeSoTheNextSoftRefreshTriesAgain()
    {
        await Seed();
        PlayMore(Incomplete);
        _steam.Results[Incomplete] = new AchievementsResult.Failed("Steam returned HTTP 500 after retries.", 500);
        _steam.Results[Complete] = Fetch(("ACH_A", true));
        await Service().RunSoftAsync(A, Ct);
        Assert.Equal(0, (await Games(A))[Incomplete].PlaytimeAtFetchMinutes);

        _steam.Results[Incomplete] = Fetch(("ACH_A", true), ("ACH_B", true));
        _steam.Fetches.Clear();
        await Service().RunSoftAsync(A, Ct);
        Assert.Equal([Incomplete], _steam.Fetches);
    }

    [Fact]
    public async Task AHardRefreshStillFetchesEveryGameAndSavesThePlaytimeAtTheFetch()
    {
        await Seed();
        _steam.Fetches.Clear();

        await Service().RunHardAsync(A, Ct);

        Assert.Equal(4, _steam.Fetches.Count);
        Assert.Equal(100, (await Games(A))[Complete].PlaytimeAtFetchMinutes);
    }

    // Every game stored, then "Complete" drops below 100% in a hard refresh. Broken stays completed.
    private async Task LoseCompletion()
    {
        await Seed();
        _steam.Results[Complete] = Fetch(("ACH_A", true), ("ACH_NEW", false));
        await Service().RunHardAsync(A, Ct);
        Assert.NotNull((await Games(A))[Complete].LostCompletionSince);
    }
}
