using ReAchieve.Core.Security;
using ReAchieve.Core.Steam;
using Xunit;

namespace ReAchieve.Tests.Logging;

public class SecretRedactorTests
{
    // Fake values are built at runtime so no literal ever looks like a real key or SteamID.
    private static readonly string FakeKey = new string('a', 16) + new string('b', 16);
    private static readonly string FakeSteamId = "7656119" + new string('1', 10);

    [Fact]
    public void Redact_ReplacesKeyAndSteamIdQueryValues_KeepsOtherParameters()
    {
        var url = "https://example.test/Api/GetOwnedGames/v0001/?key=" + FakeKey + "&steamid=" + FakeSteamId + "&appid=440&format=json";

        var result = SecretRedactor.Redact(url);

        Assert.DoesNotContain(FakeKey, result);
        Assert.DoesNotContain(FakeSteamId, result);
        Assert.Contains("appid=440", result);
        Assert.Contains("format=json", result);
        Assert.Contains("key=" + SecretRedactor.Placeholder, result);
    }

    [Theory]
    [InlineData("?KEY={0}")]
    [InlineData("?x=1&Key={0}&y=2")]
    [InlineData("?x=1&key={0}")]
    [InlineData("?x=1&key={0}#frag")]
    public void Redact_HandlesCaseAndPosition(string template)
    {
        var result = SecretRedactor.Redact("https://example.test/p" + string.Format(template, FakeKey));

        Assert.DoesNotContain(FakeKey, result);
    }

    [Fact]
    public void Redact_RedactsPluralSteamIdsParameter()
    {
        var result = SecretRedactor.Redact("https://example.test/p?key=" + FakeKey + "&steamids=" + FakeSteamId + "," + FakeSteamId + "&format=json");

        Assert.DoesNotContain(FakeKey, result);
        Assert.DoesNotContain(FakeSteamId, result);
        Assert.Contains("format=json", result);
    }

    [Theory]
    [InlineData("https://example.test/p?a=1&amp;key={0}&amp;b=2")]
    [InlineData("https://example.test/p%3Fkey%3D{0}%26b%3D2")]
    [InlineData("https://redirect.test/?u=https%3A%2F%2Fexample.test%2Fp%3Fkey%3D{0}%26steamid%3D{1}")]
    [InlineData("https://example.test/p?KEY%3D{0}")]
    public void Redact_HandlesEncodedAndHtmlEscapedForms(string template)
    {
        var result = SecretRedactor.Redact(string.Format(template, FakeKey, FakeSteamId));

        Assert.DoesNotContain(FakeKey, result);
        Assert.DoesNotContain(FakeSteamId, result);
    }

    [Fact]
    public void Redact_HandlesEscapedKeyValueAndTextInsideMessages()
    {
        var text = "Request failed for 'https://example.test/p?key=" + Uri.EscapeDataString(FakeKey) + "&appid=1' (timeout)";

        var result = SecretRedactor.Redact(text);

        Assert.DoesNotContain(FakeKey, result);
        Assert.Contains("(timeout)", result);
        Assert.Contains("appid=1", result);
    }

    [Fact]
    public void Redact_NullAndEmpty_AreReturnedUnchanged()
    {
        Assert.Null(SecretRedactor.Redact((string?)null));
        Assert.Equal(string.Empty, SecretRedactor.Redact(string.Empty));
        Assert.Equal("nothing to see", SecretRedactor.Redact("nothing to see"));
    }

    [Fact]
    public void Redact_Uri_RedactsQuery()
    {
        var uri = new Uri("https://example.test/p?key=" + FakeKey + "&steamid=" + FakeSteamId);

        var result = SecretRedactor.Redact(uri);

        Assert.DoesNotContain(FakeKey, result);
        Assert.DoesNotContain(FakeSteamId, result);
    }

    [Fact]
    public void SteamApiException_RedactsItsMessage()
    {
        var ex = new SteamApiException("failed: https://example.test/p?key=" + FakeKey + "&appid=1", 500);

        Assert.DoesNotContain(FakeKey, ex.Message);
        Assert.DoesNotContain(FakeKey, ex.ToString());
    }
}
