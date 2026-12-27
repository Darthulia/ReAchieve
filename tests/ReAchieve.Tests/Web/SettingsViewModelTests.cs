using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ReAchieve.Core.Settings;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Tests.Persistence;
using ReAchieve.Web.ViewModels;
using Xunit;

namespace ReAchieve.Tests.Web;

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly SettingsStore _store;

    public SettingsViewModelTests() =>
        _store = new SettingsStore(_database.Factory, new Defaults(), NullLogger<SettingsStore>.Instance);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task SavedValuesTakeEffect()
    {
        var page = new SettingsViewModel(_store);
        await page.LoadAsync(Ct);

        page.Form!.Concurrency = 8;
        await page.SaveAsync(Ct);

        Assert.Empty(page.Errors);
        Assert.NotNull(page.Message);
        Assert.Equal(8, (await _store.LoadAsync(Ct)).Concurrency);
    }

    [Fact]
    public async Task InvalidValuesAreRejectedAndStayInTheForm()
    {
        var page = new SettingsViewModel(_store);
        await page.LoadAsync(Ct);

        page.Form!.Concurrency = 0;
        await page.SaveAsync(Ct);

        Assert.Single(page.Errors);
        Assert.Null(page.Message);
        Assert.Equal(0, page.Form.Concurrency);
        Assert.Equal(4, (await _store.LoadAsync(Ct)).Concurrency);
    }

    [Fact]
    public async Task AddedAndRemovedRarityTiersAreSaved()
    {
        var page = new SettingsViewModel(_store);
        await page.LoadAsync(Ct);

        page.Tiers.RemoveAt(0);
        page.AddTier();
        await page.SaveAsync(Ct);

        Assert.Empty(page.Errors);
        Assert.Equal(["Epic", "Rare", "New tier"], RarityTiers.Parse((await _store.LoadAsync(Ct)).RarityTiers)!.Select(x => x.Name));
    }

    [Fact]
    public async Task ResetRestoresTheDefaults()
    {
        await _store.SaveAsync(new AppSettings { Concurrency = 9, DailyRefreshEnabled = false }, Ct);
        var page = new SettingsViewModel(_store);
        await page.LoadAsync(Ct);

        await page.ResetAsync(Ct);

        Assert.Equal(new AppSettings(), page.Form);
        Assert.Equal(new AppSettings(), await _store.LoadAsync(Ct));
        Assert.NotNull(page.Message);
    }

    private sealed class Defaults : IOptionsMonitor<AppSettings>
    {
        public AppSettings CurrentValue => new();

        public AppSettings Get(string? name) => CurrentValue;

        public IDisposable? OnChange(Action<AppSettings, string?> listener) => null;
    }
}
