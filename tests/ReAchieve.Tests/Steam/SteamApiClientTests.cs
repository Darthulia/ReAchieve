using System.Net;
using System.Text;
using ReAchieve.Core.Configuration;
using ReAchieve.Core.Steam;
using ReAchieve.Infrastructure.Steam;
using Xunit;

namespace ReAchieve.Tests.Steam;

public class SteamApiClientTests
{
    // Fake values are built at runtime so no literal ever looks like a real key or SteamID.
    private static readonly string FakeKey = new string('a', 16) + new string('b', 16);
    private static readonly string FakeSteamId = "7656119" + new string('1', 10);

    private sealed class FakeResolver(string? key) : ISteamCredentialResolver
    {
        public SecretResolution ResolveApiKey() => key is null ? SecretResolution.NotSet : SecretResolution.Valid(key, "test");

        public SecretResolution ResolveSteamId() => SecretResolution.NotSet;
    }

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

    private static (SteamApiClient Client, FakeHandler Handler) Create(
        Func<HttpRequestMessage, HttpResponseMessage> respond, string? key = "default")
    {
        var handler = new FakeHandler(respond);
        var http = new HttpClient(handler) { BaseAddress = new SteamApiOptions().BaseAddress };
        return (new SteamApiClient(http, new FakeResolver(key == "default" ? FakeKey : key)), handler);
    }

    private const string NormalJson = """
        {"response":{"game_count":2,"games":[
          {"appid":1001,"name":"Test Game One","playtime_forever":125,"playtime_2weeks":15,"rtime_last_played":1700000000},
          {"appid":1002,"name":"Test Game Two","playtime_forever":0,"rtime_last_played":0}
        ]}}
        """;

    [Fact]
    public async Task NormalList_MapsGames()
    {
        var (client, _) = Create(_ => Json(NormalJson));

        var games = await client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken);

        Assert.Equal(2, games.Count);
        Assert.Equal(new OwnedGame(1001, "Test Game One", TimeSpan.FromMinutes(125), DateTimeOffset.FromUnixTimeSeconds(1700000000), TimeSpan.FromMinutes(15)), games[0]);
        Assert.Equal(new OwnedGame(1002, "Test Game Two", TimeSpan.Zero, null), games[1]);
    }

    [Fact]
    public async Task Request_UsesCorrectUrlAndParameters()
    {
        var (client, handler) = Create(_ => Json(NormalJson));

        await client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        var uri = request.RequestUri!;
        Assert.Equal("api.steampowered.com", uri.Host);
        Assert.Equal("/IPlayerService/GetOwnedGames/v0001/", uri.AbsolutePath);
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        Assert.Equal(FakeKey, query["key"]);
        Assert.Equal(FakeSteamId, query["steamid"]);
        Assert.Equal("true", query["include_played_free_games"]);
        Assert.Equal("true", query["include_appinfo"]);
        Assert.Equal("json", query["format"]);
    }

    [Fact]
    public async Task EmptyLibrary_ReturnsEmptyList()
    {
        var (client, _) = Create(_ => Json("""{"response":{"game_count":0,"games":[]}}"""));

        Assert.Empty(await client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task EmptyLibrary_WithoutGamesArray_ReturnsEmptyList()
    {
        var (client, _) = Create(_ => Json("""{"response":{"game_count":0}}"""));

        Assert.Empty(await client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PrivateProfile_EmptyResponseObject_ThrowsPrivateProfile()
    {
        var (client, _) = Create(_ => Json("""{"response":{}}"""));

        await Assert.ThrowsAsync<SteamPrivateProfileException>(() => client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Http401And403_ThrowAuthorization(HttpStatusCode status)
    {
        var (client, _) = Create(_ => Json("{}", status));

        var ex = await Assert.ThrowsAsync<SteamAuthorizationException>(() => client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken));
        Assert.Equal((int)status, ex.StatusCode);
    }

    [Fact]
    public async Task Http500_ThrowsGenericApiException_NotAuthorizationOrPrivate()
    {
        var (client, _) = Create(_ => Json("{}", HttpStatusCode.InternalServerError));

        var ex = await Assert.ThrowsAsync<SteamApiException>(() => client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken));
        Assert.IsNotType<SteamAuthorizationException>(ex);
        Assert.IsNotType<SteamPrivateProfileException>(ex);
        Assert.Equal(500, ex.StatusCode);
    }

    [Fact]
    public async Task MalformedJson_ThrowsApiException()
    {
        var (client, _) = Create(_ => Json("not json"));

        await Assert.ThrowsAsync<SteamApiException>(() => client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task NetworkFailure_ThrowsApiException_WithoutKeyInMessage()
    {
        var (client, _) = Create(_ => throw new HttpRequestException("boom " + FakeKey));

        var ex = await Assert.ThrowsAsync<SteamApiException>(() => client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken));
        Assert.DoesNotContain(FakeKey, ex.ToString());
    }

    [Fact]
    public async Task PipelineTimeout_ThrowsApiExceptionThatSaysSo()
    {
        var (client, _) = Create(_ => throw new Polly.Timeout.TimeoutRejectedException());

        var ex = await Assert.ThrowsAsync<SteamApiException>(() => client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken));
        Assert.Equal("The request to Steam timed out.", ex.Message);
    }

    [Fact]
    public async Task MissingKey_ThrowsAuthorization_WithoutCallingNetwork()
    {
        var (client, handler) = Create(_ => Json(NormalJson), key: null);

        await Assert.ThrowsAsync<SteamAuthorizationException>(() => client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ErrorMessages_NeverContainKey()
    {
        foreach (var status in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.InternalServerError })
        {
            var (client, _) = Create(_ => Json("{}", status));
            var ex = await Assert.ThrowsAnyAsync<SteamApiException>(() => client.GetOwnedGamesAsync(FakeSteamId, TestContext.Current.CancellationToken));
            Assert.DoesNotContain(FakeKey, ex.ToString());
        }
    }

    [Fact]
    public async Task Cancellation_Propagates()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var (client, _) = Create(_ => Json(NormalJson));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetOwnedGamesAsync(FakeSteamId, cts.Token));
    }
}
