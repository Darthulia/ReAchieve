using System.Net;
using ReAchieve.Core.Steam;
using ReAchieve.Infrastructure.Steam;
using Xunit;

namespace ReAchieve.Tests.Steam;

/// <summary>The keyless store lookup of header image paths (#148).</summary>
public class StoreAssetsClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ItBuildsTheHeaderUrlAndSendsNoKeyOrSteamId()
    {
        var handler = new Handler(HttpStatusCode.OK, """
            {"response":{"store_items":[
              {"appid":1001,"assets":{"asset_url_format":"steam/apps/1001/${FILENAME}?t=5","header":"abc/header.jpg"}},
              {"appid":1002}
            ]}}
            """);

        var urls = await Client(handler).GetHeaderUrlsAsync([1001, 1002], Ct);

        Assert.Equal(
            "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/1001/abc/header.jpg?t=5",
            Assert.Single(urls).Value);
        var sent = Uri.UnescapeDataString(handler.Requested!.AbsoluteUri);
        Assert.StartsWith("https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=", sent);
        Assert.Contains("\"ids\":[{\"appid\":1001},{\"appid\":1002}]", sent);
        Assert.Contains("\"include_assets\":true", sent);
        Assert.DoesNotContain("key=", sent);
        Assert.DoesNotContain("steamid", sent);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "{}")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, "{}")]
    public async Task AnUnusableAnswerThrows(HttpStatusCode status, string body)
    {
        await Assert.ThrowsAsync<SteamApiException>(() => Client(new Handler(status, body)).GetHeaderUrlsAsync([1], Ct));
    }

    private static StoreAssetsClient Client(Handler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://api.steampowered.com/") });

    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public Uri? Requested { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requested = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
