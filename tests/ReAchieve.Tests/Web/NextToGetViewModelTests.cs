using ReAchieve.Core.Domain;
using ReAchieve.Web.ViewModels;
using Xunit;

namespace ReAchieve.Tests.Web;

public class NextToGetViewModelTests
{
    private static readonly string ProfileA = "7656119" + new string('1', 10);

    private readonly FakeGameLibrary _library = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NoProfileSelected_QueriesNothing()
    {
        var viewModel = new NextToGetViewModel(_library, IgnoreStore(), new FakeProfileSelection(null));

        await viewModel.LoadAsync(Ct);

        Assert.True(viewModel.IsLoaded);
        Assert.False(viewModel.HasProfile);
        Assert.Empty(viewModel.PageGames);
        Assert.Equal(0, _library.Calls);
    }

    [Fact]
    public async Task OrdersByExactShareThenFewerLeftThenMostRecentlyPlayed()
    {
        var viewModel = await Loaded(
            Game("Low", 1, 10),
            Game("Many left", 5, 10),
            Game("Never", 1, 2),
            Game("Almost", 9994, 10000),
            Game("Old", 1, 2, played: Day(1)),
            Game("Closer", 9996, 10000),
            Game("Recent", 1, 2, played: Day(2)));

        Assert.Equal(["Closer", "Almost", "Recent", "Old", "Never", "Many left", "Low"], Names(viewModel));
    }

    [Fact]
    public async Task LeavesOutCompletedAndNoAchievementGames()
    {
        var viewModel = await Loaded(
            Game("Open", 0, 3),
            Game("Done", 3, 3),
            new Game { AppId = 90, Name = "Plain", HasAchievements = false },
            new Game { AppId = 91, Name = "Unchecked" });

        Assert.Equal(["Open"], Names(viewModel));
        Assert.Equal(1, viewModel.MatchCount);
    }

    [Fact]
    public async Task ALostCompletionGameIsListedWithItsMarker()
    {
        var lost = Game("Lost", 9, 10);
        lost.LostCompletionSince = Day(3);

        var viewModel = await Loaded(lost);

        Assert.Equal(Day(3), Assert.Single(viewModel.PageGames).LostCompletionSince);
    }

    [Fact]
    public async Task AnIgnoredGameIsLeftOut()
    {
        var ignored = Game("Ignored", 9, 10);
        ignored.IgnoredInNextToGet = true;

        var viewModel = await Loaded(ignored, Game("Open", 1, 10));

        Assert.Equal(["Open"], Names(viewModel));
        Assert.Equal(1, viewModel.MatchCount);
    }

    [Fact]
    public async Task IgnoringAGameTakesItOffTheListAndStaysAfterAReload()
    {
        var viewModel = await Loaded(Game("Gone", 9, 10), Game("Open", 1, 10));

        await viewModel.IgnoreAsync(viewModel.PageGames[0].AppId);

        Assert.Equal(["Open"], Names(viewModel));
        Assert.Equal(1, viewModel.MatchCount);
        await viewModel.LoadAsync(Ct);
        Assert.Equal(["Open"], Names(viewModel));
    }

    [Fact]
    public async Task IgnoringTheOnlyGameOfTheLastPageGoesBackAPage()
    {
        var games = Enumerable.Range(1, NextToGetViewModel.PageSize + 1).Select(i => Game($"Game {i}", 1, 2));
        var viewModel = await Loaded([.. games]);
        viewModel.Page = 2;

        await viewModel.IgnoreAsync(viewModel.PageGames[0].AppId);

        Assert.Equal(1, viewModel.PageCount);
        Assert.Equal(1, viewModel.Page);
    }

    [Fact]
    public async Task TheListIsShownAPageAtATime()
    {
        var games = Enumerable.Range(1, NextToGetViewModel.PageSize + 1).Select(i => Game($"Game {i}", 1, 2));

        var viewModel = await Loaded([.. games]);

        Assert.Equal(2, viewModel.PageCount);
        Assert.Equal(NextToGetViewModel.PageSize, viewModel.PageGames.Count);
        viewModel.Page = 5;
        Assert.Equal(2, viewModel.Page);
        Assert.Single(viewModel.PageGames);
    }

    private FakeSavedGames IgnoreStore() => new()
    {
        SetIgnored = (profileId, appId, ignored) =>
        {
            Assert.Equal(ProfileA, profileId);
            _library.Games.Single(g => g.AppId == appId).IgnoredInNextToGet = ignored;
        },
    };

    private static DateTime Day(int day) => new(2026, 1, day, 0, 0, 0, DateTimeKind.Utc);

    private static Game Game(string name, int unlocked, int total, DateTime? played = null) => new()
    {
        AppId = name.Aggregate(17, (hash, c) => unchecked((hash * 31) + c)),
        Name = name,
        HasAchievements = true,
        UnlockedAchievements = unlocked,
        TotalAchievements = total,
        LastPlayedAt = played,
    };

    private static IEnumerable<string> Names(NextToGetViewModel viewModel) => viewModel.PageGames.Select(g => g.Name);

    private async Task<NextToGetViewModel> Loaded(params Game[] games)
    {
        _library.Games = games;
        var viewModel = new NextToGetViewModel(_library, IgnoreStore(), new FakeProfileSelection(ProfileA));
        await viewModel.LoadAsync(Ct);
        return viewModel;
    }
}
