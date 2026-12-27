using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ReAchieve.Core.Configuration;
using ReAchieve.Infrastructure.Configuration;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Infrastructure.Secrets;
using ReAchieve.Tests.Persistence;
using Xunit;

namespace ReAchieve.Tests.Configuration;

/// <summary>Real Data Protection with a key ring in a temp folder.</summary>
public sealed class StoredApiKeyTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("sad-keys-");
    private readonly List<ServiceProvider> _providers = [];

    public void Dispose()
    {
        _providers.ForEach(p => p.Dispose());
        _db.Dispose();
        _temp.Delete(recursive: true);
    }

    private static string FakeKey(char c) => new(c, 32);

    [Fact]
    public async Task ASavedKeyIsReadBackByANewApp()
    {
        await Store(Build("ring")).SaveAsync(FakeKey('a'), TestContext.Current.CancellationToken);

        var again = Build("ring");

        Assert.Equal(StoredKeyState.Readable, Store(again).ReadState());
        Assert.Equal(FakeKey('a'), Resolve(again).Value);
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(_temp.FullName, "ring"), "key-*.xml"));
    }

    [Fact]
    public async Task SavingAgainReplacesTheKey()
    {
        var app = Build("ring");

        await Store(app).SaveAsync(FakeKey('a'), TestContext.Current.CancellationToken);
        await Store(app).SaveAsync(FakeKey('b'), TestContext.Current.CancellationToken);

        Assert.Equal(FakeKey('b'), Resolve(app).Value);
    }

    [Fact]
    public async Task TheStoredColumnNeverContainsThePlaintext()
    {
        await Store(Build("ring")).SaveAsync(FakeKey('a'), TestContext.Current.CancellationToken);

        using var context = _db.Factory.CreateWithoutProfile();
        var row = await context.StoredSecrets.SingleAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(FakeKey('a'), row.ProtectedValue, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeKey('a'), _db.Dump(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AKeyThatCannotBeDecryptedCountsAsNotSetAndTheFallbackApplies()
    {
        await Store(Build("ring")).SaveAsync(FakeKey('a'), TestContext.Current.CancellationToken);

        var elsewhere = Build("other-ring");
        var withFallback = Build("other-ring", FakeKey('e'));

        Assert.Equal(StoredKeyState.Unreadable, Store(elsewhere).ReadState());
        Assert.Equal(SecretStatus.NotSet, Resolve(elsewhere).Status);
        Assert.Equal(FakeKey('e'), Resolve(withFallback).Value);
    }

    [Fact]
    public async Task TheUiKeyWinsOverTheFallback()
    {
        var app = Build("ring", FakeKey('e'));
        Assert.Equal(StoredKeyState.None, Store(app).ReadState());
        Assert.Equal(FakeKey('e'), Resolve(app).Value);

        await Store(app).SaveAsync(FakeKey('a'), TestContext.Current.CancellationToken);

        Assert.Equal(FakeKey('a'), Resolve(app).Value);
    }

    private static IApiKeyStore Store(IServiceProvider app) => app.GetRequiredService<IApiKeyStore>();

    private static SecretResolution Resolve(IServiceProvider app) =>
        app.GetRequiredService<ISteamCredentialResolver>().ResolveApiKey();

    private ServiceProvider Build(string ring, string? fallback = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Steam:ApiKey"] = fallback })
            .Build());
        services.AddSingleton<IAppDbContextFactory>(_db.Factory);
        services.AddSteamCredentials();
        services.AddStoredApiKey(Path.Combine(_temp.FullName, ring));
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return provider;
    }
}
