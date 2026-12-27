using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Stores;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Tests.Persistence;
using Xunit;

namespace ReAchieve.Tests.Settings;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly StubOptions _defaults = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private SettingsStore NewStore() => new(_database.Factory, _defaults, NullLogger<SettingsStore>.Instance);

    private List<SettingOverride> Rows()
    {
        using var context = _database.Factory.CreateWithoutProfile();
        return context.SettingOverrides.OrderBy(s => s.Name).ToList();
    }

    private void Insert(string name, string value)
    {
        using var context = _database.Factory.CreateWithoutProfile();
        context.SettingOverrides.Add(new SettingOverride { Name = name, Value = value });
        context.SaveChanges();
    }

    [Fact]
    public async Task WithNothingSavedTheDefaultsAreReturned()
    {
        _defaults.CurrentValue = new AppSettings { Concurrency = 7 };

        var settings = await NewStore().LoadAsync(Ct);

        Assert.Equal(_defaults.CurrentValue, settings);
        Assert.NotSame(_defaults.CurrentValue, settings);
        Assert.Empty(Rows());
    }

    [Fact]
    public async Task EverySavedValueIsReadBack()
    {
        var changed = new AppSettings
        {
            Concurrency = 2,
            BatchDelayMilliseconds = 500,
            MaxAttempts = 5,
            BackoffBaseMilliseconds = 2000,
            SanityThresholdPercent = 75,
            RarityTiers = RarityTiers.Format([new("Mythic", 0.5, "#112233")]),
            PageWidthPercent = 90,
            GamesPerRow = 7,
            DailyEarliestTime = new TimeOnly(6, 30),
            DailyRefreshEnabled = false,
            NotificationPopoverCount = 12,
            CompletedMark = CompletedMarkStyle.Ribbon,
            CompletedGlowColor = "#12abEF",
            CompletedRibbonSizePercent = 150,
        };

        await NewStore().SaveAsync(changed, Ct);

        Assert.Equal(changed, await NewStore().LoadAsync(Ct));
    }

    [Fact]
    public async Task OnlyValuesThatDifferFromTheDefaultsAreStored()
    {
        var store = NewStore();
        await store.SaveAsync(new AppSettings { Concurrency = 2, MaxAttempts = 4 }, Ct);
        await store.SaveAsync(new AppSettings { Concurrency = 8 }, Ct);

        var row = Assert.Single(Rows());
        Assert.Equal((nameof(AppSettings.Concurrency), "8"), (row.Name, row.Value));

        _defaults.CurrentValue = new AppSettings { MaxAttempts = 6 };
        var settings = await store.LoadAsync(Ct);
        Assert.Equal((8, 6), (settings.Concurrency, settings.MaxAttempts));
    }

    [Fact]
    public async Task ASecondReadSeesANewValueWithoutARestart()
    {
        var reader = NewStore();
        Assert.Equal(4, (await reader.LoadAsync(Ct)).Concurrency);

        await NewStore().SaveAsync(new AppSettings { Concurrency = 9 }, Ct);

        Assert.Equal(9, (await reader.LoadAsync(Ct)).Concurrency);
    }

    [Fact]
    public async Task ResetGoesBackToTheDefaults()
    {
        var store = NewStore();
        await store.SaveAsync(new AppSettings { Concurrency = 2, DailyRefreshEnabled = false }, Ct);

        await store.ResetAsync(Ct);

        Assert.Empty(Rows());
        Assert.Equal(new AppSettings(), await store.LoadAsync(Ct));
    }

    [Fact]
    public async Task InvalidValuesAreRejectedAndNothingIsChanged()
    {
        var store = NewStore();
        await store.SaveAsync(new AppSettings { Concurrency = 2 }, Ct);

        var ex = await Assert.ThrowsAsync<SettingsValidationException>(
            () => store.SaveAsync(new AppSettings { Concurrency = 0, MaxAttempts = 99 }, Ct));

        Assert.Equal(2, ex.Errors.Count);
        Assert.Contains(nameof(AppSettings.Concurrency), ex.Message, StringComparison.Ordinal);
        Assert.Equal(2, (await store.LoadAsync(Ct)).Concurrency);
    }

    [Theory]
    [InlineData(nameof(AppSettings.Concurrency), "many")]
    [InlineData(nameof(AppSettings.Concurrency), "500")]
    [InlineData(nameof(AppSettings.DailyEarliestTime), "25:99")]
    [InlineData("NoSuchSetting", "1")]
    [InlineData(nameof(AppSettings.CompletedMark), "Banner")]
    [InlineData(nameof(AppSettings.CompletedMark), "7")]
    [InlineData(nameof(AppSettings.CompletedGlowColor), "red; x: y")]
    [InlineData(nameof(AppSettings.CompletedRibbonSizePercent), "500")]
    public async Task AnUnusableStoredValueFallsBackToItsDefault(string name, string value)
    {
        Insert(name, value);
        Insert(nameof(AppSettings.MaxAttempts), "5");

        var settings = await NewStore().LoadAsync(Ct);

        Assert.Equal(new AppSettings { MaxAttempts = 5 }, settings);
    }

    [Fact]
    public async Task UnreadableStoredRarityTiersFallBackToTheDefaultTiers()
    {
        Insert(nameof(AppSettings.RarityTiers), "nonsense");
        Insert(nameof(AppSettings.Concurrency), "2");

        var settings = await NewStore().LoadAsync(Ct);

        Assert.Equal(new AppSettings { Concurrency = 2 }, settings);
    }

    [Fact]
    public async Task InvalidDefaultsAreReportedWithAClearMessage()
    {
        _defaults.CurrentValue = new AppSettings { Concurrency = 0 };

        var ex = await Assert.ThrowsAsync<SettingsValidationException>(() => NewStore().LoadAsync(Ct));

        Assert.Contains(nameof(AppSettings.Concurrency), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DefaultsComeFromTheSettingsConfigurationSection()
    {
        var root = Path.Combine(Path.GetTempPath(), "fake-data-root-" + Guid.NewGuid().ToString("N"));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Settings:Concurrency"] = "6",
                ["Settings:DailyEarliestTime"] = "07:15",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAppDatabase(root);
        services.AddAppSettings(configuration);
        using var provider = services.BuildServiceProvider();

        Assert.IsType<SettingsStore>(provider.GetRequiredService<ISettingsStore>());
        var defaults = provider.GetRequiredService<IOptionsMonitor<AppSettings>>().CurrentValue;
        Assert.Equal(new AppSettings { Concurrency = 6, DailyEarliestTime = new TimeOnly(7, 15) }, defaults);
    }

    private sealed class StubOptions : IOptionsMonitor<AppSettings>
    {
        public AppSettings CurrentValue { get; set; } = new();

        public AppSettings Get(string? name) => CurrentValue;

        public IDisposable? OnChange(Action<AppSettings, string?> listener) => null;
    }
}
