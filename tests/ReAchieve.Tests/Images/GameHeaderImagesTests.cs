using ReAchieve.Core.Steam;
using Xunit;

namespace ReAchieve.Tests.Images;

/// <summary>The lazy, batched and cached header image lookup (#148).</summary>
public class GameHeaderImagesTests
{
    private readonly FakeStore _store = new();

    private GameHeaderImages Images() => new(_store, TimeProvider.System);

    [Fact]
    public async Task RequestsMadeTogetherAreOneCallAndAnswersAreCached()
    {
        _store.Urls[1] = "https://example.invalid/1.jpg";
        var images = Images();

        var answers = await Task.WhenAll(images.FindAsync(1), images.FindAsync(2), images.FindAsync(1));
        var again = await images.FindAsync(2);

        Assert.Equal(["https://example.invalid/1.jpg", null, "https://example.invalid/1.jpg"], answers);
        Assert.Null(again);
        Assert.Equal([1, 2], Assert.Single(_store.Calls));
        Assert.True(images.TryGetKnown(1, out var known));
        Assert.Equal("https://example.invalid/1.jpg", known);
        Assert.True(images.TryGetKnown(2, out var none));
        Assert.Null(none);
    }

    [Fact]
    public async Task ALargeSetIsSplitIntoBatches()
    {
        var images = Images();

        await Task.WhenAll(Enumerable.Range(1, GameHeaderImages.BatchSize + 1).Select(images.FindAsync));

        Assert.Equal([GameHeaderImages.BatchSize, 1], _store.Calls.Select(c => c.Count));
    }

    [Fact]
    public async Task AFailedLookupGivesNoImageAndIsTriedAgain()
    {
        _store.Urls[1] = "https://example.invalid/1.jpg";
        _store.Fail = true;
        var images = Images();

        Assert.Null(await images.FindAsync(1));
        Assert.False(images.TryGetKnown(1, out _));

        _store.Fail = false;
        Assert.Equal("https://example.invalid/1.jpg", await images.FindAsync(1));
    }

    private sealed class FakeStore : IStoreAssetsClient
    {
        public Dictionary<int, string> Urls { get; } = [];

        public List<IReadOnlyList<int>> Calls { get; } = [];

        public bool Fail { get; set; }

        public Task<IReadOnlyDictionary<int, string>> GetHeaderUrlsAsync(
            IReadOnlyList<int> appIds, CancellationToken cancellationToken = default)
        {
            Calls.Add([.. appIds]);
            if (Fail)
            {
                throw new SteamApiException("The request to Steam failed.");
            }

            return Task.FromResult<IReadOnlyDictionary<int, string>>(
                appIds.Where(Urls.ContainsKey).ToDictionary(id => id, id => Urls[id]));
        }
    }
}
