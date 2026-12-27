using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;
using Xunit;

namespace ReAchieve.Tests.Refresh;

/// <summary>Failure handling of the hard refresh (#24, #52): aborts, the sanity check and unknown games.</summary>
public sealed partial class RefreshServiceTests
{
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task ARefusalPartWayThroughAbortsWithoutAnyDataChange(int status)
    {
        await Seed();
        ChangeEverything();
        FailTheOwnedListFromTheRecheck(new SteamAuthorizationException("Steam rejected the API key.", status));
        _steam.Results[NoAchievements] = new AchievementsResult.AuthorizationFailed("Steam rejected the API key.", status);
        _settings.Value = new AppSettings { Concurrency = 1 };
        var before = _database.Dump();

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(before, _database.Dump());
        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        Assert.Equal((0, 0), (summary.GamesChanged, summary.Events));
        Assert.DoesNotContain(Broken, _steam.Fetches.Skip(4));
        var message = await SingleFailureMessage(summary);
        Assert.Contains("API key", message.Text, StringComparison.Ordinal);
        Assert.Contains("public", message.Text, StringComparison.Ordinal);
        Assert.Contains("No saved data was changed", message.Text, StringComparison.Ordinal);
        Assert.Null(message.AppId);
        var row = (await _log.ListAsync(A, Ct))[0];
        Assert.Equal((RefreshOutcome.Aborted, 3, 0, 0, 1),
            (row.Outcome, row.GamesChecked, row.GamesChanged, row.Events, row.GamesFailed));
        Assert.Equal(summary.Message, _progress.Current.LastResult!.Message);
        Assert.Single(_diagnostics.Stopped);
        Assert.True(_coordinator.TryStartBulk(RefreshMode.Hard).Started);
    }

    [Fact]
    public async Task ARefusalCancelsTheFetchesStillInFlight()
    {
        await Seed();
        var before = _database.Dump();
        _steam.OnFetchAsync = async (appId, token) =>
        {
            if (appId != Complete)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
        };
        _steam.Results[Complete] = new AchievementsResult.AuthorizationFailed("Steam rejected the API key.", 401);
        FailTheOwnedListFromTheRecheck(new SteamAuthorizationException("Steam rejected the API key.", 401));

        var summary = await Service().RunHardAsync(A, Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);

        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        Assert.Equal(before, _database.Dump());
    }

    [Theory]
    [MemberData(nameof(AbortingOwnedListFailures))]
    public async Task ARefusedOrPrivateOwnedListAbortsAndSaysWhy(Exception error, string phrase)
    {
        await Seed();
        ChangeEverything();
        var before = _database.Dump();
        _steam.OnOwned = () => throw error;

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        Assert.Equal(before, _database.Dump());
        var message = await SingleFailureMessage(summary);
        Assert.Contains(phrase, message.Text, StringComparison.Ordinal);
        Assert.Contains("No saved data was changed", message.Text, StringComparison.Ordinal);
    }

    public static TheoryData<Exception, string> AbortingOwnedListFailures() => new()
    {
        { new SteamAuthorizationException("Steam rejected the API key (HTTP 401).", 401), "API key" },
        { new SteamPrivateProfileException(), "private" },
    };

    [Theory]
    [InlineData(50, 2, true)]
    [InlineData(50, 1, false)]
    [InlineData(50, 0, false)]
    [InlineData(75, 3, true)]
    [InlineData(75, 2, false)]
    [InlineData(100, 3, false)]
    [InlineData(0, 0, true)]
    public async Task TheSanityCheckComparesTheListWithTheKnownGames(int threshold, int listed, bool accepted)
    {
        await Seed();
        ChangeEverything();
        _settings.Value = new AppSettings { SanityThresholdPercent = threshold };
        _steam.Owned.RemoveRange(listed, _steam.Owned.Count - listed);
        _steam.Fetches.Clear();
        var before = _database.Dump();

        var summary = await Service().RunHardAsync(A, Ct);

        if (accepted)
        {
            Assert.Equal((RefreshOutcome.Succeeded, listed), (summary.Outcome, summary.GamesChecked));
            return;
        }

        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        Assert.Empty(_steam.Fetches);
        Assert.Equal(before, _database.Dump());
        var message = await SingleFailureMessage(summary);
        Assert.Contains($"{listed} of the 4", message.Text, StringComparison.Ordinal);
        Assert.Contains($"{threshold}%", message.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnknownGamesDoNotMakeUpForMissingKnownOnes()
    {
        await Seed();
        _steam.Owned.Clear();
        for (var appId = 100; appId < 108; appId++)
        {
            _steam.Add(appId, "Other " + appId, Fetch(("ACH_A", false)));
        }

        var before = _database.Dump();

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        Assert.Equal(before, _database.Dump());
    }

    [Fact]
    public async Task TheSanityCheckCountsOnlyTheNamedProfilesGames()
    {
        await Seed();
        _steam.Owned.RemoveRange(1, _steam.Owned.Count - 1);

        var summary = await Service().RunHardAsync(B, Ct);

        Assert.Equal(RefreshOutcome.Succeeded, summary.Outcome);
    }

    [Fact]
    public async Task ManyFailedGamesStayUnknownWithoutEvents()
    {
        await Seed();
        ChangeEverything();
        foreach (var appId in new[] { Complete, NoAchievements, Broken })
        {
            _steam.Results[appId] = new AchievementsResult.Failed("The request to Steam timed out.");
        }

        var complete = (await Games(A))[Complete];

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal((RefreshOutcome.Succeeded, 4, 1, 0),
            (summary.Outcome, summary.GamesChecked, summary.GamesChanged, summary.Events));
        Assert.Equal([Complete, NoAchievements, Broken], summary.FailedGames.Select(f => f.AppId).ToArray());
        var after = (await Games(A))[Complete];
        Assert.Equal((complete.LastCheckedAt, 1, (DateTime?)null),
            (after.LastCheckedAt, after.TotalAchievements, after.LostCompletionSince));
        Assert.DoesNotContain(await _notifications.ListAsync(A, Ct), n => n.Type == NotificationType.LostCompletion);
    }

    [Fact]
    public async Task ARunWhereEveryGameFailsIsAFailureAndNotAFullCheck()
    {
        await Seed();
        var firstCheck = await _log.FindLastSuccessfulHardAsync(A, Ct);
        foreach (var appId in _steam.Results.Keys.ToList())
        {
            _steam.Results[appId] = new AchievementsResult.Failed("The request to Steam failed.");
        }

        _steam.Owned[0] = _steam.Owned[0] with { Playtime = TimeSpan.FromMinutes(999) };
        _clock.Now = Start.AddDays(1);
        var before = _database.Dump();

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal((RefreshOutcome.Failed, 4, 4), (summary.Outcome, summary.GamesChecked, summary.FailedGames.Count));
        Assert.Equal(before, _database.Dump());
        var message = await SingleFailureMessage(summary);
        Assert.Contains("None of the 4 games", message.Text, StringComparison.Ordinal);
        Assert.Equal(firstCheck!.Id, (await _log.FindLastSuccessfulHardAsync(A, Ct))!.Id);
    }

    [Fact]
    public async Task AnUnexpectedErrorFetchingOneGameLeavesOnlyThatGameUnknown()
    {
        _steam.OnFetch = appId =>
        {
            if (appId == Complete)
            {
                throw new ArgumentOutOfRangeException(nameof(appId), "fake");
            }
        };

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Succeeded, summary.Outcome);
        Assert.Equal([Complete, Broken], summary.FailedGames.Select(f => f.AppId).ToArray());
        var stored = await Games(A);
        Assert.Equal([Incomplete, NoAchievements], stored.Keys.Order().ToArray());
        Assert.Equal(Complete, Assert.Single(_diagnostics.Errors).AppId);
    }

    [Fact]
    public async Task AStorageErrorForOneGameLeavesOnlyThatGameUnknown()
    {
        var summary = await Service(new HookedStore(_games, failingAppId: Incomplete)).RunHardAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Succeeded, summary.Outcome);
        Assert.Equal([Incomplete, Broken], summary.FailedGames.Select(f => f.AppId).ToArray());
        var stored = await Games(A);
        Assert.Equal([Complete, NoAchievements], stored.Keys.Order().ToArray());
        Assert.Equal(2, _progress.Current.LastResult!.Failed);
        Assert.Equal(Incomplete, Assert.Single(_diagnostics.Errors).AppId);
    }

    [Fact]
    public async Task WhenEverySaveFailsTheMessageBlamesSavingNotSteam()
    {
        await Seed();
        ChangeEverything();
        var before = _database.Dump();

        var summary = await Service(new HookedStore(_games, failEverySave: true)).RunHardAsync(A, Ct);

        Assert.Equal((RefreshOutcome.Failed, 4), (summary.Outcome, summary.FailedGames.Count));
        Assert.Equal(before, _database.Dump());
        var message = await SingleFailureMessage(summary);
        Assert.Contains("saving the results failed", message.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Steam", message.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("network", message.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NothingIsSavedUntilEveryGameHasBeenFetched()
    {
        _settings.Value = new AppSettings { Concurrency = 1 };
        var savedDuringFetch = -1;
        _steam.OnFetchAsync = async (appId, _) =>
        {
            if (appId == Broken)
            {
                savedDuringFetch = (await Games(A)).Count;
            }
        };

        await Service().RunHardAsync(A, Ct);

        Assert.Equal(0, savedDuringFetch);
        Assert.Equal(3, (await Games(A)).Count);
    }

    [Fact]
    public async Task CancellingOnceSavingHasStartedIsIgnored()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var store = new HookedStore(_games, onSave: cancel.Cancel);

        var summary = await Service(store).RunHardAsync(A, cancel.Token);

        Assert.Equal(RefreshOutcome.Succeeded, summary.Outcome);
        Assert.Equal(3, (await Games(A)).Count);
        Assert.Equal(RefreshOutcome.Succeeded, Assert.Single(await _log.ListAsync(A, Ct)).Outcome);
    }

    [Fact]
    public async Task AGameRefreshedOnItsOwnAfterItsFetchIsFetchedAgain()
    {
        await Seed();
        _settings.Value = new AppSettings { Concurrency = 1 };
        _steam.Fetches.Clear();
        _steam.OnFetchAsync = async (appId, token) =>
        {
            if (appId != Incomplete)
            {
                return;
            }

            // A per-game refresh of the already fetched game, while the bulk run is still going.
            using var lease = _coordinator.TryStartGame(A, Complete).Lease!;
            _steam.Results[Complete] = Fetch(("ACH_A", true), ("ACH_NEW", false));
            await new GameDetectionService(_games, _clock)
                .ApplyAsync(A, Complete, "Complete", _steam.Results[Complete], cancellationToken: token);
        };

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(2, _steam.Fetches.Count(id => id == Complete));
        Assert.Equal(0, summary.Events);
        Assert.Equal(2, (await Games(A))[Complete].TotalAchievements);
        var types = (await _notifications.ListAsync(A, Ct)).Select(n => n.Type).ToList();
        Assert.Single(types, NotificationType.LostCompletion);
        Assert.DoesNotContain(NotificationType.CompletionRegained, types);
        Assert.DoesNotContain(NotificationType.AchievementsRemoved, types);
    }

    // A first refresh in which every game is stored: 4 known games.
    private async Task Seed()
    {
        _steam.Results[Broken] = Fetch(("ACH_A", true));
        var summary = await Service().RunHardAsync(A, Ct);
        Assert.Equal((RefreshOutcome.Succeeded, 0), (summary.Outcome, summary.FailedGames.Count));
    }

    // Changes that would all be saved, with events, if the refresh went through.
    private void ChangeEverything()
    {
        _steam.Results[Complete] = Fetch(("ACH_A", true), ("ACH_NEW", false));
        _steam.Results[Incomplete] = Fetch(("ACH_A", true), ("ACH_B", true));
        _steam.Owned[0] = _steam.Owned[0] with { Playtime = TimeSpan.FromMinutes(999), LastPlayed = Start };
        _steam.Owned[1] = _steam.Owned[1] with { Playtime = TimeSpan.FromMinutes(5) };
        _clock.Now = Start.AddDays(1);
    }

    private async Task<Notification> SingleFailureMessage(RefreshSummary summary)
    {
        var message = Assert.Single(
            await _notifications.ListAsync(A, Ct), n => n.Type == NotificationType.RefreshFailed);
        Assert.Equal("Refresh failed", message.Title);
        Assert.Equal(summary.Message, message.Text);
        return message;
    }
}
