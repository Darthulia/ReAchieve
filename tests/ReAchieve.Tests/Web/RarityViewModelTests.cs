using Microsoft.Extensions.Logging.Abstractions;
using ReAchieve.Core.Achievements;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;
using ReAchieve.Web.ViewModels;
using Xunit;

namespace ReAchieve.Tests.Web;

public class RarityViewModelTests
{
    private static readonly string ProfileA = "7656119" + new string('1', 10);

    private readonly FakeStore _store = new();
    private readonly FakeData _data = new();
    private AppSettings _settings = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RarestComeFirstAndUnknownPercentagesLast()
    {
        _store.Rows = [Row("UNKNOWN", null), Row("COMMON", 80), Row("RARE", 0.5)];
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(Ct);

        Assert.Equal(["RARE", "COMMON", "UNKNOWN"], viewModel.PageItems.Select(i => i.Achievement.ApiName));
        Assert.Null(viewModel.PageItems[2].Band);
    }

    [Theory]
    [InlineData(0.99, "Legendary")]
    [InlineData(1, "Epic")]
    [InlineData(4.99, "Epic")]
    [InlineData(5, "Rare")]
    [InlineData(20, "Common")]
    public async Task AValueOnAThresholdBelongsToTheMoreCommonTier(double percent, string tier)
    {
        _store.Rows = [Row("ONE", percent)];
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(Ct);

        Assert.Equal(tier, Assert.Single(viewModel.PageItems).Band!.Name);
    }

    [Fact]
    public async Task TheThresholdsComeFromTheSettings()
    {
        _settings = new AppSettings
        {
            RarityTiers = RarityTiers.Format([new("Second", 30, "#000000"), new("First", 10, "#000000")]),
        };
        _store.Rows = [Row("A", 9), Row("B", 29), Row("C", 30)];
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(Ct);

        Assert.Equal(
            ["First", "Second", "Common"],
            viewModel.PageItems.Select(i => i.Band!.Name));
    }

    [Fact]
    public async Task TheListIsShownAPageAtATime()
    {
        _store.Rows = [.. Enumerable.Range(0, RarityViewModel.PageSize + 1).Select(i => Row($"A{i}", i))];
        var viewModel = ViewModel(ProfileA);
        await viewModel.LoadAsync(Ct);

        viewModel.Page = 5;

        Assert.Equal(2, viewModel.PageCount);
        Assert.Equal(2, viewModel.Page);
        Assert.Single(viewModel.PageItems);
    }

    [Fact]
    public async Task PercentagesAreAskedForOncePerGameAndTheListIsReadAgain()
    {
        _store.Rows = [Row("A", null), Row("B", null)];
        var viewModel = ViewModel(ProfileA);
        await viewModel.LoadAsync(Ct);
        _data.OnPercents = () => _store.Rows = [Row("A", 7), Row("B", 2)];

        await viewModel.LoadPercentagesAsync(Ct);

        Assert.Equal([1], Assert.Single(_data.Asked));
        Assert.Equal(["B", "A"], viewModel.PageItems.Select(i => i.Achievement.ApiName));
    }

    [Fact]
    public async Task IconsAreAskedForOnlyWhereAGameHasNone()
    {
        _store.Rows = [Row("A", 1), Row("B", 2) with { AppId = 2, IconUrl = "icon" }];
        var viewModel = ViewModel(ProfileA);
        await viewModel.LoadAsync(Ct);

        await viewModel.LoadIconsAsync(Ct);

        Assert.Equal([1], _data.SchemasAsked);
    }

    [Fact]
    public async Task NoProfileSelected_ReadsNothing()
    {
        _store.Rows = [Row("A", 1)];
        var viewModel = ViewModel(null);

        await viewModel.LoadAsync(Ct);
        await viewModel.LoadPercentagesAsync(Ct);

        Assert.False(viewModel.HasProfile);
        Assert.Empty(viewModel.PageItems);
        Assert.Empty(_data.Asked);
    }

    private static UnlockedAchievement Row(string apiName, double? percent) =>
        new(1, "Game", apiName, null, percent, null);

    private RarityViewModel ViewModel(string? profileId) => new(
        _store, _data, new FakeSettings(() => _settings), new FakeProfileSelection(profileId),
        NullLogger<RarityViewModel>.Instance);

    private sealed class FakeSettings(Func<AppSettings> current) : ISettingsStore
    {
        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(current());

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ResetAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeData : IAchievementData
    {
        public List<IReadOnlyCollection<int>> Asked { get; } = [];

        public Action? OnPercents { get; set; }

        public List<int> SchemasAsked { get; } = [];

        public Task<bool> EnsureSchemaAsync(string profileId, int appId, CancellationToken cancellationToken = default)
        {
            SchemasAsked.Add(appId);
            return Task.FromResult(false);
        }

        public Task<int> EnsureGlobalPercentsAsync(
            string profileId, IReadOnlyCollection<int> appIds, IProgress<(int Done, int Total)>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Asked.Add(appIds);
            OnPercents?.Invoke();
            return Task.FromResult(appIds.Count);
        }
    }

    private sealed class FakeStore : IAchievementDataStore
    {
        public IReadOnlyList<UnlockedAchievement> Rows { get; set; } = [];

        public Task<IReadOnlyList<UnlockedAchievement>> ListUnlockedAsync(
            string profileId, CancellationToken cancellationToken = default) => Task.FromResult(Rows);

        public Task<IReadOnlyList<GameCacheState>> ListCacheStatesAsync(
            string profileId, IReadOnlyCollection<int> appIds, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SaveSchemaAsync(
            string profileId, int appId, GameSchema schema, int achievementCount,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task SaveGlobalPercentsAsync(
            string profileId, int appId, IReadOnlyDictionary<string, double> percents, DateTime fetchedAtUtc,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
