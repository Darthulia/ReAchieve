using ReAchieve.Core.Configuration;
using ReAchieve.Web.Setup;
using Xunit;

namespace ReAchieve.Tests.Setup;

public class SetupStatusServiceTests
{
    // Fake values are built at runtime so no literal ever looks like a real key.
    private static string FakeKey() => new string('b', 16) + new string('b', 16);

    private sealed class FakeSource(string name, string? key) : ISteamSecretSource
    {
        public string Name { get; } = name;

        public string? GetApiKey() => key;

        public string? GetSteamId() => null;
    }

    private static SetupStatusService Service(params ISteamSecretSource[] sources) =>
        new(new SteamCredentialResolver(sources));

    [Fact]
    public void NoKey_IsNotConfigured_AndStatusIsNotSet()
    {
        var service = Service(new FakeSource("config", null));

        Assert.False(service.IsApiKeyConfigured);
        Assert.Equal(SecretStatus.NotSet, service.ApiKeyStatus);
    }

    [Fact]
    public void EmptyPlaceholder_IsNotConfigured()
    {
        var service = Service(new FakeSource("config", string.Empty));

        Assert.False(service.IsApiKeyConfigured);
    }

    [Fact]
    public void MalformedKey_IsNotConfigured()
    {
        var service = Service(new FakeSource("config", "too short"));

        Assert.False(service.IsApiKeyConfigured);
        Assert.Equal(SecretStatus.Invalid, service.ApiKeyStatus);
    }

    [Fact]
    public void ValidKey_IsConfigured()
    {
        var service = Service(new FakeSource("config", FakeKey()));

        Assert.True(service.IsApiKeyConfigured);
        Assert.Equal(SecretStatus.Valid, service.ApiKeyStatus);
    }

    [Fact]
    public void ValidKeyInLaterSource_IsConfigured()
    {
        var service = Service(new FakeSource("stored", null), new FakeSource("config", FakeKey()));

        Assert.True(service.IsApiKeyConfigured);
    }
}
