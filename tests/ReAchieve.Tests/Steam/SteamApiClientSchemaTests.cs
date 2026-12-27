using System.Net;
using System.Text;
using ReAchieve.Core.Steam;
using Xunit;

namespace ReAchieve.Tests.Steam;

/// <summary>GetPlayerSummaries, GetSchemaForGame and global percentages (issue #6). Canned responses, fake HTTP only.</summary>
public class SteamApiClientSchemaTests
{
    // Fake values are built at runtime so no literal ever looks like a real key or SteamID.
    private static readonly string FakeKey = new string('e', 16) + new string('f', 16);
    private static readonly string FakeSteamId = "7656119" + new string('3', 10);
    private const int AppId = 4242;

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static (ISteamApiClient Client, FakeHandler Handler) Create(Func<HttpRequestMessage, HttpResponseMessage> respond, string? key = "default")
    {
        var handler = new FakeHandler(respond);
        var host = new SteamTestHost(handler, key == "default" ? FakeKey : key);
        return (host.Client, handler);
    }

    // ---- GetPlayerSummaries ----

    private const string SummaryJson = """
        {"response":{"players":[{"steamid":"x","personaname":"Test Person","avatarfull":"https://example.test/a_full.jpg","avatar":"https://example.test/a.jpg","extra":1}]}}
        """;

    [Fact]
    public async Task Summary_MapsNameAndAvatar_AndSendsKeyAndSteamIdsOnce()
    {
        var (client, handler) = Create(_ => Json(SummaryJson));

        var summary = await client.GetPlayerSummaryAsync(FakeSteamId, TestContext.Current.CancellationToken);

        Assert.Equal(new PlayerSummary("Test Person", "https://example.test/a_full.jpg"), summary);
        var uri = Assert.Single(handler.Requests).RequestUri!;
        Assert.Contains("ISteamUser/GetPlayerSummaries/", uri.AbsolutePath);
        Assert.Contains("steamids=" + FakeSteamId, uri.Query);
        Assert.Contains("key=" + FakeKey, uri.Query);
    }

    [Fact]
    public async Task Summary_MissingAvatar_IsNull()
    {
        var (client, _) = Create(_ => Json("""{"response":{"players":[{"personaname":"Only Name"}]}}"""));

        var summary = await client.GetPlayerSummaryAsync(FakeSteamId, TestContext.Current.CancellationToken);

        Assert.Equal(new PlayerSummary("Only Name", null), summary);
    }

    [Fact]
    public async Task Summary_EmptyPlayerList_ReturnsNull()
    {
        var (client, _) = Create(_ => Json("""{"response":{"players":[]}}"""));

        Assert.Null(await client.GetPlayerSummaryAsync(FakeSteamId, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Summary_AuthStatus_ThrowsAuthorization(HttpStatusCode status)
    {
        var (client, _) = Create(_ => Json("{}", status));

        var ex = await Assert.ThrowsAsync<SteamAuthorizationException>(() => client.GetPlayerSummaryAsync(FakeSteamId, TestContext.Current.CancellationToken));
        Assert.Equal((int)status, ex.StatusCode);
    }

    [Fact]
    public async Task Summary_MissingKey_ThrowsAuthorizationWithoutCallingSteam()
    {
        var (client, handler) = Create(_ => Json(SummaryJson), key: null);

        await Assert.ThrowsAsync<SteamAuthorizationException>(() => client.GetPlayerSummaryAsync(FakeSteamId, TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"response":{"players":[{"steamid":"x"}]}}""")]
    public async Task Summary_UnreadableOrNamelessResponse_ThrowsApiException(string body)
    {
        var (client, _) = Create(_ => Json(body));

        await Assert.ThrowsAsync<SteamApiException>(() => client.GetPlayerSummaryAsync(FakeSteamId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Summary_ServerError_ThrowsApiExceptionWithStatus()
    {
        var (client, _) = Create(_ => Json("{}", HttpStatusCode.InternalServerError));

        var ex = await Assert.ThrowsAsync<SteamApiException>(() => client.GetPlayerSummaryAsync(FakeSteamId, TestContext.Current.CancellationToken));
        Assert.Equal(500, ex.StatusCode);
    }

    // ---- GetSchemaForGame ----

    private const string SchemaJson = """
        {"game":{"gameName":"Test Game","gameVersion":"3","availableGameStats":{"stats":[{"name":"s"}],"achievements":[
          {"name":"ACH_ONE","defaultvalue":0,"displayName":"First","hidden":0,"description":"Do one thing","icon":"https://example.test/one.jpg","icongray":"https://example.test/one_g.jpg"},
          {"name":"ACH_SECRET","defaultvalue":0,"displayName":"Secret","hidden":1,"icon":"https://example.test/s.jpg","icongray":"https://example.test/s_g.jpg"},
          {"name":"ACH_SECRET2","displayName":"Secret Two","hidden":1,"description":"Text the API returned anyway"}
        ]}}}
        """;

    [Fact]
    public async Task Schema_MapsFieldsAndKeepsHiddenFlagAndReturnedText()
    {
        var (client, handler) = Create(_ => Json(SchemaJson));

        var result = await client.GetSchemaForGameAsync(AppId, TestContext.Current.CancellationToken);

        var items = Assert.IsType<SteamResult<GameSchema>.Success>(result).Value.Achievements;
        Assert.Equal(3, items.Count);
        Assert.Equal(new AchievementDefinition("ACH_ONE", "First", "Do one thing", "https://example.test/one.jpg", "https://example.test/one_g.jpg", false), items[0]);
        Assert.Equal(new AchievementDefinition("ACH_SECRET", "Secret", null, "https://example.test/s.jpg", "https://example.test/s_g.jpg", true), items[1]);
        Assert.Equal(new AchievementDefinition("ACH_SECRET2", "Secret Two", "Text the API returned anyway", null, null, true), items[2]);

        var uri = Assert.Single(handler.Requests).RequestUri!;
        Assert.Contains("ISteamUserStats/GetSchemaForGame/", uri.AbsolutePath);
        Assert.Contains("appid=" + AppId, uri.Query);
        Assert.Contains("l=english", uri.Query);
        Assert.Contains("key=" + FakeKey, uri.Query);
    }

    [Theory]
    [InlineData("""{"game":{}}""")]
    [InlineData("""{"game":{"gameName":"No Achievements","availableGameStats":{"stats":[{"name":"s"}]}}}""")]
    [InlineData("""{"game":{"availableGameStats":{"achievements":[]}}}""")]
    public async Task Schema_MissingGameOrNoAchievements_IsNotFound(string body)
    {
        var (client, _) = Create(_ => Json(body));

        Assert.IsType<SteamResult<GameSchema>.NotFound>(await client.GetSchemaForGameAsync(AppId, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"game":{"availableGameStats":{"achievements":"nope"}}}""")]
    [InlineData("""{"game":{"availableGameStats":{"achievements":[{"displayName":"no name field"}]}}}""")]
    public async Task Schema_Unreadable_IsFailedNeverNotFound(string body)
    {
        var (client, _) = Create(_ => Json(body));

        Assert.IsType<SteamResult<GameSchema>.Failed>(await client.GetSchemaForGameAsync(AppId, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Schema_AuthStatus_IsAuthorizationFailed(HttpStatusCode status)
    {
        var (client, _) = Create(_ => Json("{}", status));

        var result = await client.GetSchemaForGameAsync(AppId, TestContext.Current.CancellationToken);

        Assert.Equal((int)status, Assert.IsType<SteamResult<GameSchema>.AuthorizationFailed>(result).StatusCode);
    }

    [Fact]
    public async Task Schema_MissingKey_IsAuthorizationFailedWithoutCallingSteam()
    {
        var (client, handler) = Create(_ => Json(SchemaJson), key: null);

        Assert.IsType<SteamResult<GameSchema>.AuthorizationFailed>(await client.GetSchemaForGameAsync(AppId, TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task Schema_OtherErrorStatus_IsFailed(HttpStatusCode status)
    {
        var (client, _) = Create(_ => Json("{}", status));

        var failed = Assert.IsType<SteamResult<GameSchema>.Failed>(await client.GetSchemaForGameAsync(AppId, TestContext.Current.CancellationToken));
        Assert.Equal((int)status, failed.StatusCode);
    }

    [Fact]
    public async Task Schema_NetworkError_IsFailedWithFixedText()
    {
        var (client, _) = Create(r => throw new HttpRequestException("boom " + r.RequestUri));

        var failed = Assert.IsType<SteamResult<GameSchema>.Failed>(await client.GetSchemaForGameAsync(AppId, TestContext.Current.CancellationToken));
        Assert.DoesNotContain(FakeKey, failed.Reason);
    }

    // ---- GetGlobalAchievementPercentagesForApp ----

    private const string PercentJson = """
        {"achievementpercentages":{"achievements":[
          {"name":"ACH_ONE","percent":45.5},
          {"name":"ACH_TWO","percent":"3.25"},
          {"name":"ACH_THREE","percent":0}
        ]}}
        """;

    [Fact]
    public async Task Percentages_MapsNumberAndStringPercents_AndSendsNoKey()
    {
        var (client, handler) = Create(_ => Json(PercentJson));

        var result = await client.GetGlobalAchievementPercentagesAsync(AppId, TestContext.Current.CancellationToken);

        var items = Assert.IsType<SteamResult<IReadOnlyList<GlobalAchievementPercentage>>.Success>(result).Value;
        Assert.Equal(
            [new GlobalAchievementPercentage("ACH_ONE", 45.5), new GlobalAchievementPercentage("ACH_TWO", 3.25), new GlobalAchievementPercentage("ACH_THREE", 0)],
            items);

        var uri = Assert.Single(handler.Requests).RequestUri!;
        Assert.Contains("GetGlobalAchievementPercentagesForApp", uri.AbsolutePath);
        Assert.Contains("gameid=" + AppId, uri.Query);
        Assert.DoesNotContain("key=", uri.Query);
    }

    [Fact]
    public async Task Percentages_WorksWithoutAKey()
    {
        var (client, handler) = Create(_ => Json(PercentJson), key: null);

        Assert.IsType<SteamResult<IReadOnlyList<GlobalAchievementPercentage>>.Success>(
            await client.GetGlobalAchievementPercentagesAsync(AppId, TestContext.Current.CancellationToken));
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData("""{"achievementpercentages":{"achievements":[]}}""")]
    [InlineData("""{"achievementpercentages":{}}""")]
    public async Task Percentages_Empty_IsNotFound(string body)
    {
        var (client, _) = Create(_ => Json(body));

        Assert.IsType<SteamResult<IReadOnlyList<GlobalAchievementPercentage>>.NotFound>(
            await client.GetGlobalAchievementPercentagesAsync(AppId, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"achievementpercentages":{"achievements":[{"name":"A","percent":"abc"}]}}""")]
    [InlineData("""{"achievementpercentages":{"achievements":[{"percent":1}]}}""")]
    public async Task Percentages_Unreadable_IsFailed(string body)
    {
        var (client, _) = Create(_ => Json(body));

        Assert.IsType<SteamResult<IReadOnlyList<GlobalAchievementPercentage>>.Failed>(
            await client.GetGlobalAchievementPercentagesAsync(AppId, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Percentages_ErrorStatus_IsFailed_NotAuthorizationBecauseNoKeyIsSent(HttpStatusCode status)
    {
        var (client, _) = Create(_ => Json("{}", status));

        var failed = Assert.IsType<SteamResult<IReadOnlyList<GlobalAchievementPercentage>>.Failed>(
            await client.GetGlobalAchievementPercentagesAsync(AppId, TestContext.Current.CancellationToken));
        Assert.Equal((int)status, failed.StatusCode);
    }
}
