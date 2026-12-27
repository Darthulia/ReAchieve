using System.Net;
using System.Text;
using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Steam;
using ReAchieve.Tests.Steam;
using Xunit;

namespace ReAchieve.Tests.Refresh;

/// <summary>
/// Telling a 401/403 for one game apart from a bad key or a private profile (#85): the owned list is asked again.
/// </summary>
public sealed partial class RefreshServiceTests
{
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task ARefusalForOneGameWhileTheOwnedListStillWorksLeavesOnlyThatGameUnknown(int status)
    {
        await Seed();
        ChangeEverything();
        _steam.Results[Complete] = Refusal(status);
        var callsBefore = _steam.OwnedCalls;

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal((RefreshOutcome.Succeeded, 4), (summary.Outcome, summary.GamesChecked));
        Assert.Equal([new FailedGame(Complete, "Complete")], summary.FailedGames);
        Assert.Equal(2, _steam.OwnedCalls - callsBefore);
        var games = await Games(A);
        Assert.Equal((1, (DateTime?)null), (games[Complete].TotalAchievements, games[Complete].LostCompletionSince));
        Assert.Equal(2, games[Incomplete].UnlockedAchievements);
        var types = (await _notifications.ListAsync(A, Ct)).Select(n => n.Type).ToList();
        Assert.DoesNotContain(NotificationType.LostCompletion, types);
        Assert.DoesNotContain(NotificationType.RefreshFailed, types);
        Assert.Empty(_diagnostics.Aborted);
        Assert.Equal(Complete, Assert.Single(_diagnostics.Failed).AppId);
        Assert.Equal(1, _progress.Current.LastResult!.Failed);
    }

    [Theory]
    [MemberData(nameof(AbortingOwnedListFailures))]
    public async Task ARefusalAbortsWhenTheOwnedListIsNowRefusedOrPrivate(Exception error, string phrase)
    {
        await Seed();
        ChangeEverything();
        _steam.Results[Incomplete] = Refusal(403);
        FailTheOwnedListFromTheRecheck(error);
        var before = _database.Dump();

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        Assert.Equal(before, _database.Dump());
        var message = await SingleFailureMessage(summary);
        Assert.Contains(phrase, message.Text, StringComparison.Ordinal);
        Assert.Contains("No saved data was changed", message.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARefusalThatCannotBeCheckedEndsTheRunWithoutDataChanges()
    {
        await Seed();
        ChangeEverything();
        _steam.Results[Incomplete] = Refusal(403);
        FailTheOwnedListFromTheRecheck(new SteamApiException("Steam returned HTTP 500.", 500));
        var before = _database.Dump();

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Failed, summary.Outcome);
        Assert.Equal(before, _database.Dump());
        var message = await SingleFailureMessage(summary);
        Assert.StartsWith("Steam returned HTTP 500.", message.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AKeyRevokedAfterAnEarlierRefusalForOneGameStillAborts()
    {
        await Seed();
        ChangeEverything();
        _settings.Value = new AppSettings { Concurrency = 1 };
        _steam.Results[Complete] = Refusal(403);
        var revoked = false;
        _steam.OnOwned = () =>
        {
            if (revoked)
            {
                throw new SteamAuthorizationException("Steam rejected the API key.", 401);
            }
        };
        _steam.OnFetch = appId =>
        {
            if (appId == Incomplete)
            {
                revoked = true;
                foreach (var id in _steam.Results.Keys.ToList())
                {
                    _steam.Results[id] = Refusal(401);
                }
            }
        };
        var before = _database.Dump();

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        Assert.Equal(before, _database.Dump());
        Assert.DoesNotContain(Broken, _steam.Fetches.Skip(4));
    }

    [Fact]
    public async Task TheLastRefusalsAreCheckedAgainBeforeAnythingIsSaved()
    {
        await Seed();
        ChangeEverything();
        _settings.Value = new AppSettings { Concurrency = 1 };
        _steam.Results[Complete] = Refusal(403);
        _steam.Results[Incomplete] = Refusal(403);
        _steam.Results[NoAchievements] = Refusal(403);

        // The list, the checks after the first and second refusal, then the profile turns private.
        var calls = 0;
        _steam.OnOwned = () =>
        {
            if (++calls > 3)
            {
                throw new SteamPrivateProfileException();
            }
        };
        var before = _database.Dump();

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        Assert.Equal(4, calls);
        Assert.Equal(before, _database.Dump());
    }

    [Fact]
    public async Task ManyRefusedGamesDoNotAskForTheOwnedListEveryTime()
    {
        for (var appId = 100; appId < 164; appId++)
        {
            _steam.Add(appId, "Refused " + appId, Refusal(403));
        }

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal((RefreshOutcome.Succeeded, 65), (summary.Outcome, summary.FailedGames.Count));

        // The list, after refusals 1, 2, 4, 8, 16, 32 and 64, and at most once more at the end.
        Assert.InRange(_steam.OwnedCalls, 2, 9);
    }

    [Fact]
    public async Task WhenNoGamesAchievementsCanBeReadARefusalAbortsEvenIfTheOwnedListWorks()
    {
        await Seed();
        ChangeEverything();
        foreach (var appId in new[] { Complete, Incomplete, Broken })
        {
            _steam.Results[appId] = Refusal(403);
        }

        var before = _database.Dump();

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Aborted, summary.Outcome);
        Assert.Equal(before, _database.Dump());
        var message = await SingleFailureMessage(summary);
        Assert.Contains("refused the request for Complete", message.Text, StringComparison.Ordinal);
        Assert.Equal(Complete, message.AppId);
        Assert.Single(_diagnostics.Aborted);
    }

    [Fact]
    public async Task ARefusedReFetchDuringSavingLeavesOnlyThatGameUnknown()
    {
        await Seed();
        ChangeEverything();
        _settings.Value = new AppSettings { Concurrency = 1 };
        _steam.OnFetch = appId =>
        {
            if (appId == Incomplete)
            {
                // A per-game refresh of the already fetched game; its re-fetch is then refused.
                _coordinator.TryStartGame(A, Complete).Lease!.Dispose();
                _steam.Results[Complete] = Refusal(403);
            }
        };

        var summary = await Service().RunHardAsync(A, Ct);

        Assert.Equal(RefreshOutcome.Succeeded, summary.Outcome);
        Assert.Equal([new FailedGame(Complete, "Complete")], summary.FailedGames);
        Assert.Equal(1, (await Games(A))[Complete].TotalAchievements);
        Assert.Equal(2, (await Games(A))[Incomplete].UnlockedAchievements);
    }

    [Theory]
    [InlineData(false, RefreshOutcome.Succeeded)]
    [InlineData(true, RefreshOutcome.Aborted)]
    public async Task ThePrivateLookingAnswerForOneAppIsToldApartOverHttp(bool keyRevokedAfterwards, RefreshOutcome expected)
    {
        var ownedCalls = 0;
        using var handler = new RoutingHandler(uri =>
        {
            if (uri.AbsolutePath.Contains("GetOwnedGames", StringComparison.Ordinal))
            {
                return ++ownedCalls > 1 && keyRevokedAfterwards
                    ? Json("{}", HttpStatusCode.Forbidden)
                    : Json("""{"response":{"game_count":2,"games":[{"appid":10,"name":"One"},{"appid":20,"name":"Two"}]}}""");
            }

            return uri.Query.Contains("appid=10&", StringComparison.Ordinal)
                ? Json("""{"playerstats":{"error":"Profile is not public","success":false}}""", HttpStatusCode.Forbidden)
                : Json("""{"playerstats":{"success":true,"achievements":[{"apiname":"ACH_A","achieved":0}]}}""");
        });
        using var host = new SteamTestHost(handler, new string('c', 32));

        var summary = await Service(client: host.Client).RunHardAsync(A, Ct);

        Assert.Equal(expected, summary.Outcome);
        Assert.Equal(2, ownedCalls);
        Assert.Equal(keyRevokedAfterwards ? [] : [20], (await Games(A)).Keys.ToArray());
    }

    private static AchievementsResult.AuthorizationFailed Refusal(int status) =>
        new("Steam rejected the API key.", status);

    // The first call of the next run gets the list; every later one throws.
    private void FailTheOwnedListFromTheRecheck(Exception error)
    {
        var first = _steam.OwnedCalls + 1;
        _steam.OnOwned = () =>
        {
            if (_steam.OwnedCalls > first)
            {
                throw error;
            }
        };
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class RoutingHandler(Func<Uri, HttpResponseMessage> respond) : HttpMessageHandler
    {
        private readonly Lock _sync = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (_sync)
            {
                return Task.FromResult(respond(request.RequestUri!));
            }
        }
    }
}
