using ReAchieve.Core.Domain;
using ReAchieve.Core.OwnedGames;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Steam;
using Xunit;

namespace ReAchieve.Tests.Refresh;

/// <summary>Games added by a special rule go through every refresh like any other game (#1).</summary>
public sealed partial class RefreshServiceTests
{
    private const int HalfLife2 = 220;
    private const int EpisodeOne = 380;
    private const int EpisodeTwo = 420;

    [Fact]
    public async Task AHardRefreshSavesABaselineForAddedGamesAndLaterFindsLostCompletion()
    {
        OwnHalfLife2();

        var first = await RuledService().RunHardAsync(A, Ct);

        Assert.Equal((RefreshOutcome.Succeeded, 7, 0), (first.Outcome, first.GamesChecked, first.Events));
        var saved = (await Games(A))[EpisodeOne];
        Assert.Equal(("Half-Life 2: Episode One", 0, (DateTime?)null), (saved.Name, saved.PlaytimeMinutes, saved.LastPlayedAt));
        Assert.Equal((1, 1), (saved.TotalAchievements, saved.UnlockedAchievements));

        _steam.Results[EpisodeOne] = Fetch(("ACH_A", true), ("ACH_NEW", false));
        var second = await RuledService().RunHardAsync(A, Ct);

        Assert.Equal(2, second.Events);
        Assert.NotNull((await Games(A))[EpisodeOne].LostCompletionSince);
    }

    [Fact]
    public async Task WithoutTheParentGameNothingExtraIsRequested()
    {
        var summary = await RuledService().RunHardAsync(A, Ct);

        Assert.Equal(4, summary.GamesChecked);
        Assert.Equal([Complete, Incomplete, NoAchievements, Broken], _steam.Fetches.Order());
        Assert.Equal(1, _steam.OwnedCalls);
    }

    [Fact]
    public async Task WithoutRulesNothingIsAdded()
    {
        OwnHalfLife2();

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(5, summary.GamesChecked);
        Assert.DoesNotContain(EpisodeOne, _steam.Fetches);
    }

    [Fact]
    public async Task ASoftRefreshSkipsAnAddedGameBecauseItsPlaytimeNeverChanges()
    {
        OwnHalfLife2();
        await RuledService().RunHardAsync(A, Ct);
        _steam.Fetches.Clear();

        var summary = await RuledService().RunSoftAsync(A, Ct);

        // Incomplete and Episode Two.
        Assert.Equal((0, 2), (summary.GamesChecked, summary.GamesSkipped));
        Assert.Empty(_steam.Fetches);
    }

    [Fact]
    public async Task APerGameRefreshWorksForAnAddedGame()
    {
        OwnHalfLife2();
        await RuledService().RunHardAsync(A, Ct);
        _steam.Results[EpisodeTwo] = Fetch(("ACH_A", true));

        var summary = await RuledService().RunGameAsync(A, EpisodeTwo, Ct);

        Assert.Equal(RefreshOutcome.Succeeded, summary.Outcome);
        Assert.Equal(1, (await Games(A))[EpisodeTwo].UnlockedAchievements);
    }

    [Fact]
    public async Task ARetryFetchesAnAddedGameThatFailed()
    {
        OwnHalfLife2();
        _steam.Results[EpisodeTwo] = new AchievementsResult.Failed("Steam returned HTTP 500 after retries.", 500);
        var first = await RuledService().RunHardAsync(A, Ct);
        Assert.Contains(new FailedGame(EpisodeTwo, "Half-Life 2: Episode Two"), first.FailedGames);
        _steam.Results[EpisodeTwo] = Fetch(("ACH_A", false));
        _clock.Now = Start.AddHours(1);

        await RuledService().RunRetryAsync(A, Ct);

        Assert.True((await Games(A)).ContainsKey(EpisodeTwo));
    }

    [Fact]
    public async Task AnAddedGameSteamRefusesIsLeftOutQuietlyWhenNeverSaved()
    {
        OwnHalfLife2();
        _steam.Results[EpisodeOne] = Refusal(403);

        var summary = await RuledService().RunHardAsync(A, Ct);

        Assert.Equal((RefreshOutcome.Succeeded, 6), (summary.Outcome, summary.GamesChecked));
        Assert.Equal([new FailedGame(Broken, "Broken")], summary.FailedGames);
        Assert.False((await Games(A)).ContainsKey(EpisodeOne));
        Assert.DoesNotContain(_diagnostics.Failed, f => f.AppId == EpisodeOne);
        Assert.Equal(1, _steam.OwnedCalls);
        var last = _progress.Current.LastResult!;
        Assert.Equal((6, 6, 1), (last.Done, last.Total, last.Failed));
    }

    [Fact]
    public async Task RefusedAddedGamesDoNotAbortWhenNoOtherGameHasAchievements()
    {
        _steam.Owned.Clear();
        OwnHalfLife2();
        _steam.Results[HalfLife2] = new AchievementsResult.NoAchievements();
        _steam.Results[EpisodeOne] = Refusal(403);
        _steam.Results[EpisodeTwo] = Refusal(403);

        var summary = await RuledService().RunHardAsync(A, Ct);

        Assert.Equal((RefreshOutcome.Succeeded, 1), (summary.Outcome, summary.GamesChecked));
        Assert.Empty(summary.FailedGames);
        Assert.Equal([HalfLife2], (await Games(A)).Keys);
    }

    [Fact]
    public async Task ASavedAddedGameSteamRefusesIsUnknownAndKeepsItsData()
    {
        OwnHalfLife2();
        await RuledService().RunHardAsync(A, Ct);
        _steam.Results[EpisodeOne] = Refusal(403);

        var summary = await RuledService().RunHardAsync(A, Ct);

        Assert.Equal((RefreshOutcome.Succeeded, 0), (summary.Outcome, summary.Events));
        Assert.Contains(new FailedGame(EpisodeOne, "Half-Life 2: Episode One"), summary.FailedGames);
        var game = (await Games(A))[EpisodeOne];
        Assert.Equal((1, (DateTime?)null), (game.UnlockedAchievements, game.LostCompletionSince));
    }

    [Fact]
    public async Task AGameSteamListsItselfIsFetchedOnceAndKeepsSteamsPlaytime()
    {
        OwnHalfLife2();
        _steam.Add(EpisodeOne, "Half-Life 2: Episode One", Fetch(("ACH_A", true)), playtime: 77);

        await RuledService().RunHardAsync(A, Ct);

        Assert.Single(_steam.Fetches, id => id == EpisodeOne);
        Assert.Equal(77, (await Games(A))[EpisodeOne].PlaytimeMinutes);
    }

    // Steam lists only Half-Life 2, but answers for the episodes too.
    private void OwnHalfLife2()
    {
        _steam.Add(HalfLife2, "Half-Life 2", Fetch(("ACH_A", true)), playtime: 60);
        _steam.Results[EpisodeOne] = Fetch(("ACH_A", true));
        _steam.Results[EpisodeTwo] = Fetch(("ACH_A", false));
    }

    private RefreshService RuledService() => Service(rules: [new HalfLife2EpisodesRule()]);
}
