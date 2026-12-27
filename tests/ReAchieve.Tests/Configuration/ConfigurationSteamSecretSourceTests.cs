using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ReAchieve.Core.Configuration;
using ReAchieve.Infrastructure.Configuration;
using Xunit;

namespace ReAchieve.Tests.Configuration;

public class ConfigurationSteamSecretSourceTests
{
    private static string FakeKey(char c) => new string(c, 16) + new string(c, 16);

    private static string FakeSteamId(char digit) => "7656119" + new string(digit, 10);

    private static IConfiguration Config(params (string Key, string? Value)[] pairs) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(pairs.Select(p => new KeyValuePair<string, string?>(p.Key, p.Value)))
            .Build();

    [Fact]
    public void ReadsValuesFromTheSteamSection()
    {
        var key = FakeKey('a');
        var id = FakeSteamId('3');
        var source = new ConfigurationSteamSecretSource(Config(("Steam:ApiKey", key), ("Steam:SteamId", id)));

        Assert.Equal(key, source.GetApiKey());
        Assert.Equal(id, source.GetSteamId());
    }

    [Fact]
    public void MissingSection_ReturnsNull()
    {
        var source = new ConfigurationSteamSecretSource(Config());

        Assert.Null(source.GetApiKey());
        Assert.Null(source.GetSteamId());
    }

    [Fact]
    public void EnvironmentVariableStyleKeys_AreReadThroughTheSameSection()
    {
        // Steam__ApiKey in the environment maps to Steam:ApiKey in IConfiguration.
        var key = FakeKey('b');
        var variable = "Steam__ApiKey";
        Environment.SetEnvironmentVariable(variable, key);
        try
        {
            var fresh = new ConfigurationBuilder().AddEnvironmentVariables().Build();
            Assert.Equal(key, new ConfigurationSteamSecretSource(fresh).GetApiKey());
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
        }
    }

    [Fact]
    public void Registration_ResolvesFromConfiguration_WhenNothingIsStored()
    {
        var key = FakeKey('c');
        var services = new ServiceCollection();
        services.AddSingleton(Config(("Steam:ApiKey", key), ("Steam:SteamId", "")));
        services.AddSteamCredentials();
        using var provider = services.BuildServiceProvider();

        var resolver = provider.GetRequiredService<ISteamCredentialResolver>();

        Assert.Equal(key, resolver.ResolveApiKey().Value);
        Assert.Equal(SecretStatus.NotSet, resolver.ResolveSteamId().Status);
    }

    [Fact]
    public void Registration_StoredSourceTakesPriorityOverConfiguration()
    {
        var stored = FakeKey('d');
        var configured = FakeKey('e');
        var services = new ServiceCollection();
        services.AddSingleton(Config(("Steam:ApiKey", configured)));
        services.AddSteamCredentials();
        services.AddSingleton<IStoredSteamSecretSource>(new StoredStub(stored));
        using var provider = services.BuildServiceProvider();

        // The last IStoredSteamSecretSource registration wins in DI; the stored source is still ranked first.
        var resolver = provider.GetRequiredService<ISteamCredentialResolver>();

        Assert.Equal(stored, resolver.ResolveApiKey().Value);
    }

    private sealed class StoredStub(string key) : IStoredSteamSecretSource
    {
        public string Name => "stub";

        public string? GetApiKey() => key;

        public string? GetSteamId() => null;
    }

    [Fact]
    public void AppSettingsInTheRepo_ContainsOnlyEmptyPlaceholders()
    {
        var path = FindUp("src/ReAchieve.Web/appsettings.json");

        var config = new ConfigurationBuilder().AddJsonFile(path).Build();

        Assert.True(string.IsNullOrEmpty(config["Steam:ApiKey"]));
        Assert.True(string.IsNullOrEmpty(config["Steam:SteamId"]));
        Assert.NotNull(config.GetSection("Steam").GetChildren().SingleOrDefault(c => c.Key == "ApiKey"));
        Assert.NotNull(config.GetSection("Steam").GetChildren().SingleOrDefault(c => c.Key == "SteamId"));
    }

    [Fact]
    public void AppProject_DeclaresAUserSecretsId()
    {
        var csproj = File.ReadAllText(FindUp("src/ReAchieve.Web/ReAchieve.Web.csproj"));

        Assert.Contains("<UserSecretsId>", csproj, StringComparison.Ordinal);
    }

    private static string FindUp(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException(relative);
    }
}
