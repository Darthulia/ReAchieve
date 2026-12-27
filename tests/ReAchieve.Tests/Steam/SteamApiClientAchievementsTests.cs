using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ReAchieve.Core.Configuration;
using ReAchieve.Core.Steam;
using ReAchieve.Infrastructure.Steam;
using Xunit;

namespace ReAchieve.Tests.Steam;

public class SteamApiClientAchievementsTests
{
    // Fake values are built at runtime so no literal ever looks like a real key or SteamID.
    private static readonly string FakeKey = new string('c', 16) + new string('d', 16);
    private static readonly string FakeSteamId = "7656119" + new string('2', 10);
    private const int AppId = 4242;

    private sealed class FakeHandler(Func<int, HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(respond(Requests.Count, request));
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static (ISteamApiClient Client, FakeHandler Handler, List<TimeSpan> Delays) Create(
        Func<int, HttpRequestMessage, HttpResponseMessage> respond, string? key = "default")
    {
        var handler = new FakeHandler(respond);
        var host = new SteamTestHost(handler, key == "default" ? FakeKey : key);
        return (host.Client, handler, host.Time.Waits);
    }

    private static (ISteamApiClient Client, FakeHandler Handler, List<TimeSpan> Delays) CreateFor(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        Create((_, r) => respond(r));

    private static Task<AchievementsResult> Fetch(ISteamApiClient client) =>
        client.GetPlayerAchievementsAsync(FakeSteamId, AppId, TestContext.Current.CancellationToken);

    private const string AllUnlockedJson = """
        {"playerstats":{"steamID":"x","gameName":"Test Game","success":true,"achievements":[
          {"apiname":"ACH_ONE","achieved":1,"unlocktime":1700000000,"name":"First","description":"Do one thing","extra":"ignored"},
          {"apiname":"ACH_TWO","achieved":1,"unlocktime":1700003600,"name":"Second","description":"Do two things"}
        ],"unknown_top_level":{"a":1}}}
        """;

    private const string PartialJson = """
        {"playerstats":{"success":true,"achievements":[
          {"apiname":"ACH_ONE","achieved":1,"unlocktime":1700000000},
          {"apiname":"ACH_TWO","achieved":0,"unlocktime":0,"name":"Second"}
        ]}}
        """;

    private static IReadOnlyList<PlayerAchievement> Items(AchievementsResult r) =>
        Assert.IsType<AchievementsResult.Achievements>(r).Items;

    [Fact]
    public async Task AllUnlocked_MapsEverythingAndConvertsTimeToUtc()
    {
        var (client, _, _) = CreateFor(_ => Json(AllUnlockedJson));

        var items = Items(await Fetch(client));

        Assert.Equal(2, items.Count);
        Assert.Equal(new PlayerAchievement("ACH_ONE", true, DateTimeOffset.FromUnixTimeSeconds(1700000000), "First", "Do one thing"), items[0]);
        Assert.Equal(TimeSpan.Zero, items[0].UnlockTimeUtc!.Value.Offset);
        Assert.All(items, i => Assert.True(i.Unlocked));
    }

    [Fact]
    public async Task Partial_LockedHasNullUnlockTime_AndMissingTextIsNull()
    {
        var (client, _, _) = CreateFor(_ => Json(PartialJson));

        var items = Items(await Fetch(client));

        Assert.Equal(new PlayerAchievement("ACH_ONE", true, DateTimeOffset.FromUnixTimeSeconds(1700000000), null, null), items[0]);
        Assert.Equal(new PlayerAchievement("ACH_TWO", false, null, "Second", null), items[1]);
    }

    [Fact]
    public async Task Request_UsesCorrectUrlAndParameters()
    {
        var (client, handler, _) = CreateFor(_ => Json(AllUnlockedJson));

        await Fetch(client);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        var uri = request.RequestUri!;
        Assert.Equal("/ISteamUserStats/GetPlayerAchievements/v0001/", uri.AbsolutePath);
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        Assert.Equal(FakeKey, query["key"]);
        Assert.Equal(FakeSteamId, query["steamid"]);
        Assert.Equal(AppId.ToString(), query["appid"]);
        Assert.Equal("english", query["l"]);
        Assert.Equal("json", query["format"]);
    }

    [Fact]
    public async Task EmptyAchievementsArray_IsNoAchievements()
    {
        var (client, _, _) = CreateFor(_ => Json("""{"playerstats":{"success":true,"achievements":[]}}"""));

        Assert.IsType<AchievementsResult.NoAchievements>(await Fetch(client));
    }

    [Fact]
    public async Task SuccessWithoutAchievementsProperty_IsNoAchievements()
    {
        var (client, _, _) = CreateFor(_ => Json("""{"playerstats":{"steamID":"x","gameName":"G","success":true}}"""));

        Assert.IsType<AchievementsResult.NoAchievements>(await Fetch(client));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.OK)]
    public async Task NoStatsError_IsNoAchievements(HttpStatusCode status)
    {
        var (client, _, _) = CreateFor(_ => Json("""{"playerstats":{"error":"Requested app has no stats","success":false}}""", status));

        Assert.IsType<AchievementsResult.NoAchievements>(await Fetch(client));
    }

    [Fact]
    public async Task NoStatsError_MatchIsCaseInsensitive()
    {
        var (client, _, _) = CreateFor(_ => Json("""{"playerstats":{"error":"REQUESTED APP HAS NO STATS","success":false}}""", HttpStatusCode.BadRequest));

        Assert.IsType<AchievementsResult.NoAchievements>(await Fetch(client));
    }

    [Fact]
    public async Task OtherBadRequestError_IsFailed_NotNoAchievements()
    {
        var (client, _, _) = CreateFor(_ => Json("""{"playerstats":{"error":"Something else broke","success":false}}""", HttpStatusCode.BadRequest));

        var failed = Assert.IsType<AchievementsResult.Failed>(await Fetch(client));
        Assert.Equal(400, failed.StatusCode);
    }

    [Fact]
    public async Task SuccessFalseWithUnknownError_IsFailed()
    {
        var (client, _, _) = CreateFor(_ => Json("""{"playerstats":{"error":"Unknown thing","success":false}}"""));

        Assert.IsType<AchievementsResult.Failed>(await Fetch(client));
    }

    [Fact]
    public async Task BadRequestWithUnreadableBody_IsFailed()
    {
        var (client, _, _) = CreateFor(_ => Json("<html>bad</html>", HttpStatusCode.BadRequest));

        Assert.IsType<AchievementsResult.Failed>(await Fetch(client));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Http401And403_AreAuthorizationFailed(HttpStatusCode status)
    {
        var (client, handler, _) = CreateFor(_ => Json("""{"playerstats":{"error":"Profile is not public","success":false}}""", status));

        var result = Assert.IsType<AchievementsResult.AuthorizationFailed>(await Fetch(client));
        Assert.Equal((int)status, result.StatusCode);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task MissingKey_IsAuthorizationFailed_WithoutCallingNetwork()
    {
        var (client, handler, _) = Create((_, _) => Json(AllUnlockedJson), key: null);

        Assert.IsType<AchievementsResult.AuthorizationFailed>(await Fetch(client));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Http429ThenSuccess_RetriesAndReturnsAchievements()
    {
        var (client, handler, delays) = Create((n, _) => n == 1 ? Json("{}", HttpStatusCode.TooManyRequests) : Json(AllUnlockedJson));

        Assert.Equal(2, Items(await Fetch(client)).Count);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Single(delays);
    }

    [Fact]
    public async Task RetryAfterHeader_IsHonoured_AndCapped()
    {
        var (client, _, delays) = Create((n, _) =>
        {
            if (n > 2)
            {
                return Json(AllUnlockedJson);
            }

            var r = Json("{}", HttpStatusCode.TooManyRequests);
            r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(n == 1 ? 7 : 100000));
            return r;
        });

        Items(await Fetch(client));

        Assert.Equal([TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(60)], delays);
    }

    [Fact]
    public async Task Http500_RetriesThenIsFailed_NeverNoAchievements()
    {
        var (client, handler, delays) = CreateFor(_ => Json("{}", HttpStatusCode.InternalServerError));

        var failed = Assert.IsType<AchievementsResult.Failed>(await Fetch(client));

        Assert.Equal(500, failed.StatusCode);
        Assert.Equal(3, handler.Requests.Count(r => r.RequestUri!.AbsolutePath.Contains("GetPlayerAchievements")));
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)], delays);
    }


    private static HttpResponseMessage Http500OrSchema(HttpRequestMessage r, Func<HttpResponseMessage> schema) =>
        r.RequestUri!.AbsolutePath.Contains("GetSchemaForGame") ? schema() : Json("{}", HttpStatusCode.InternalServerError);

    [Theory]
    [InlineData("""{"game":{}}""")]
    [InlineData("""{"game":{"gameName":"X","availableGameStats":{"achievements":[]}}}""")]
    public async Task Http500_WithEmptySchema_IsNoAchievements(string schemaJson)
    {
        var (client, handler, _) = CreateFor(r => Http500OrSchema(r, () => Json(schemaJson)));

        Assert.IsType<AchievementsResult.NoAchievements>(await Fetch(client));
        Assert.Contains(handler.Requests, r => r.RequestUri!.AbsolutePath.Contains("GetSchemaForGame"));
    }

    [Fact]
    public async Task Http500_WithSchemaThatHasAchievements_StaysFailed()
    {
        const string schema = """{"game":{"availableGameStats":{"achievements":[{"name":"A","displayName":"A"}]}}}""";
        var (client, _, _) = CreateFor(r => Http500OrSchema(r, () => Json(schema)));

        var failed = Assert.IsType<AchievementsResult.Failed>(await Fetch(client));
        Assert.Equal(500, failed.StatusCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Http500_WhenSchemaFails_StaysFailed(HttpStatusCode schemaStatus)
    {
        var (client, _, _) = CreateFor(r => Http500OrSchema(r, () => Json("{}", schemaStatus)));

        Assert.IsType<AchievementsResult.Failed>(await Fetch(client));
    }

    [Fact]
    public async Task Http502_DoesNotAskForTheSchema()
    {
        var (client, handler, _) = CreateFor(_ => Json("{}", HttpStatusCode.BadGateway));

        Assert.IsType<AchievementsResult.Failed>(await Fetch(client));
        Assert.DoesNotContain(handler.Requests, r => r.RequestUri!.AbsolutePath.Contains("GetSchemaForGame"));
    }
    [Fact]
    public async Task Http500ThenSuccess_Recovers()
    {
        var (client, _, _) = Create((n, _) => n < 3 ? Json("{}", HttpStatusCode.BadGateway) : Json(AllUnlockedJson));

        Assert.Equal(2, Items(await Fetch(client)).Count);
    }

    [Fact]
    public async Task Http429Exhausted_IsFailed()
    {
        var (client, handler, _) = CreateFor(_ => Json("{}", HttpStatusCode.TooManyRequests));

        var failed = Assert.IsType<AchievementsResult.Failed>(await Fetch(client));
        Assert.Equal(429, failed.StatusCode);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("""{"playerstats":null}""")]
    [InlineData("""{"playerstats":{"success":true,"achievements":[{"achieved":1}]}}""")]
    [InlineData("""{"playerstats":{"success":true,"achievements":"oops"}}""")]
    public async Task MalformedOrIncompleteJson_IsFailed_NeverNoAchievements(string body)
    {
        var (client, _, _) = CreateFor(_ => Json(body));

        Assert.IsType<AchievementsResult.Failed>(await Fetch(client));
    }

    [Theory]
    [InlineData("")]
    [InlineData(",\"achieved\":\"1\"")]
    [InlineData(",\"achieved\":null")]
    [InlineData(",\"achieved\":2")]
    [InlineData(",\"achieved\":-1")]
    [InlineData(",\"achieved\":1.5")]
    public async Task MissingOrUnexpectedAchieved_FailsTheWholeGame(string field)
    {
        var (client, _, _) = CreateFor(_ => Json(
            """{"playerstats":{"success":true,"achievements":[{"apiname":"ACH_ONE","achieved":1},{"apiname":"ACH_TWO" """
            + field + "}]}}"));

        var failed = Assert.IsType<AchievementsResult.Failed>(await Fetch(client));
        Assert.DoesNotContain(FakeKey, failed.ToString());
        Assert.DoesNotContain("http:", failed.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("https:", failed.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData("false", false)]
    [InlineData("true", true)]
    public async Task ValidAchieved_IsRead(string value, bool unlocked)
    {
        var (client, _, _) = CreateFor(_ => Json(
            """{"playerstats":{"success":true,"achievements":[{"apiname":"ACH_ONE","achieved":""" + value + "}]}}"));

        Assert.Equal(unlocked, Assert.Single(Items(await Fetch(client))).Unlocked);
    }

    [Fact]
    public async Task NetworkFailure_IsFailed_WithoutKeyInReason()
    {
        var (client, _, _) = CreateFor(_ => throw new HttpRequestException("boom " + FakeKey));

        var failed = Assert.IsType<AchievementsResult.Failed>(await Fetch(client));
        Assert.DoesNotContain(FakeKey, failed.ToString());
    }

    [Fact]
    public async Task Timeout_IsFailed()
    {
        var (client, _, _) = CreateFor(_ => throw new TaskCanceledException("timeout"));

        Assert.IsType<AchievementsResult.Failed>(await Fetch(client));
    }

    [Fact]
    public async Task Cancellation_Propagates()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var (client, _, _) = CreateFor(_ => Json(AllUnlockedJson));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetPlayerAchievementsAsync(FakeSteamId, AppId, cts.Token));
    }

    [Fact]
    public async Task EveryFailureStatus_NeverYieldsNoAchievements_AndNeverLeaksKey()
    {
        var statuses = new[]
        {
            HttpStatusCode.BadRequest, HttpStatusCode.NotFound, HttpStatusCode.RequestTimeout, HttpStatusCode.TooManyRequests,
            HttpStatusCode.InternalServerError, HttpStatusCode.BadGateway, HttpStatusCode.ServiceUnavailable, HttpStatusCode.GatewayTimeout,
        };
        foreach (var status in statuses)
        {
            var (client, _, _) = CreateFor(_ => Json("{}", status));
            var result = await Fetch(client);
            Assert.IsType<AchievementsResult.Failed>(result);
            Assert.DoesNotContain(FakeKey, result.ToString());
        }
    }
}
