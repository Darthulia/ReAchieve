using System.Net;
using ReAchieve.Web.Hosting;
using Xunit;

namespace ReAchieve.Tests.Hosting;

public class LocalListenAddressTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Unset_UsesDefaultLocalhostPort5080(string? configured)
    {
        Assert.True(LocalListenAddress.TryParse(configured, out var listen));

        Assert.Null(listen!.Address);
        Assert.Equal(5080, listen.Port);
    }

    [Theory]
    [InlineData("http://localhost:5080", null, 5080)]
    [InlineData("http://localhost:5080/", null, 5080)]
    [InlineData("http://LOCALHOST:5081", null, 5081)]
    [InlineData("http://127.0.0.1:6000", "127.0.0.1", 6000)]
    [InlineData("http://[::1]:7000", "::1", 7000)]
    public void LoopbackUrls_AreAccepted(string configured, string? expectedAddress, int expectedPort)
    {
        Assert.True(LocalListenAddress.TryParse(configured, out var listen));

        Assert.Equal(expectedPort, listen!.Port);
        Assert.Equal(expectedAddress is null ? null : IPAddress.Parse(expectedAddress), listen.Address);
    }

    [Theory]
    [InlineData("http://0.0.0.0:5080")]
    [InlineData("http://*:5080")]
    [InlineData("http://+:5080")]
    [InlineData("http://[::]:5080")]
    [InlineData("http://192.168.1.10:5080")]
    [InlineData("http://10.0.0.5:5080")]
    [InlineData("http://example.com:5080")]
    [InlineData("http://localhost.example.com:5080")]
    [InlineData("https://localhost:5080")]
    [InlineData("http://localhost")]
    [InlineData("http://localhost:0")]
    [InlineData("http://localhost:70000")]
    [InlineData("http://localhost:5080/some/path")]
    [InlineData("http://user@localhost:5080")]
    [InlineData("localhost:5080")]
    [InlineData("not a url")]
    public void NonLoopbackOrMalformedUrls_AreRefused(string configured)
    {
        Assert.False(LocalListenAddress.TryParse(configured, out var listen));
        Assert.Null(listen);
    }

    [Fact]
    public void Resolve_RefusesWildcardWithClearMessage()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => LocalListenAddress.Resolve("http://0.0.0.0:5080"));

        Assert.Contains(LocalListenAddress.ConfigurationKey, ex.Message);
        Assert.DoesNotContain("0.0.0.0:5080", ex.Message);
    }

    [Fact]
    public void Resolve_DefaultIsTheSpecDefault()
    {
        var listen = LocalListenAddress.Resolve(null);

        Assert.Equal("http://localhost:5080", LocalListenAddress.DefaultUrl);
        Assert.Null(listen.Address);
        Assert.Equal(5080, listen.Port);
    }
}
