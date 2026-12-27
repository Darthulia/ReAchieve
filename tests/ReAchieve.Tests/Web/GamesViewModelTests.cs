using ReAchieve.Core.Domain;
using ReAchieve.Web.ViewModels;
using Xunit;

namespace ReAchieve.Tests.Web;

public class GamesViewModelTests
{
    private static readonly string ProfileA = "7656119" + new string('1', 10);

    private readonly FakeGameLibrary _library = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NoProfileSelected_QueriesNothing()
    {
        var viewModel = new GamesViewModel(_library, new FakeProfileSelection(null));

        await viewModel.LoadAsync(Ct);

        Assert.True(viewModel.IsLoaded);
        Assert.False(viewModel.HasProfile);
        Assert.Empty(viewModel.PageGames);
        Assert.Equal(0, _library.Calls);
    }

    [Fact]
    public async Task ASearchWithoutResultsIsReported()
    {
        var viewModel = await Loaded(Game("Has", 1, 2));
        Assert.False(viewModel.HasNoMatches);

        viewModel.Search = "nothing like it";

        Assert.True(viewModel.HasNoMatches);
    }

    [Fact]
    public async Task GamesWithoutAchievementsAreOnTheirOwnTab()
    {
        var viewModel = await Loaded(
            Game("Has", 1, 2),
            new Game { AppId = 90, Name = "Plain", HasAchievements = false },
            new Game { AppId = 91, Name = "Another plain", HasAchievements = false });

        Assert.Equal(["Has"], Names(viewModel));
        Assert.Equal(1, viewModel.WithAchievementsCount);
        Assert.Equal(2, viewModel.WithoutAchievementsCount);

        viewModel.Tab = GameTab.WithoutAchievements;

        Assert.Equal(["Another plain", "Plain"], Names(viewModel));
    }

    [Fact]
    public async Task ByDefaultItSortsByNameIgnoringCase()
    {
        var viewModel = await Loaded(Game("beta", 1, 2), Game("Alpha", 1, 2), Game("Gamma", 1, 2));

        Assert.Equal(["Alpha", "beta", "Gamma"], Names(viewModel));
    }

    [Fact]
    public async Task CompletionSortsHighestFirstByTheExactShare()
    {
        var viewModel = await Loaded(
            Game("Low", 1, 10),
            Game("Almost", 9994, 10000),
            Game("Closer", 9996, 10000),
            Game("Full", 2, 2));
        viewModel.Sort = GameSort.Completion;

        Assert.Equal(["Full", "Closer", "Almost", "Low"], Names(viewModel));
    }

    [Fact]
    public async Task CompletionTiesGoByFewerLeftThenMostRecentlyPlayedThenName()
    {
        var viewModel = await Loaded(
            Game("Many left", 5, 10),
            Game("Old", 1, 2, played: Day(1)),
            Game("Never b", 1, 2),
            Game("Recent", 1, 2, played: Day(2)),
            Game("Never a", 1, 2));
        viewModel.Sort = GameSort.Completion;

        Assert.Equal(["Recent", "Old", "Never a", "Never b", "Many left"], Names(viewModel));
    }

    [Fact]
    public async Task AchievementsLeftSortsFewestFirstWithHigherCompletionOnTies()
    {
        var viewModel = await Loaded(
            Game("Three left", 7, 10),
            Game("One left, half", 1, 2),
            Game("Done", 4, 4),
            Game("One left, nearly", 99, 100));
        viewModel.Sort = GameSort.AchievementsLeft;

        Assert.Equal(["Done", "One left, nearly", "One left, half", "Three left"], Names(viewModel));
    }

    [Fact]
    public async Task LastPlayedSortsMostRecentFirstAndNeverPlayedLastByName()
    {
        var viewModel = await Loaded(
            Game("Never b", 1, 2),
            Game("Old", 1, 2, played: Day(1)),
            Game("Never a", 1, 2),
            Game("Recent", 1, 2, played: Day(3)));
        viewModel.Sort = GameSort.LastPlayed;

        Assert.Equal(["Recent", "Old", "Never a", "Never b"], Names(viewModel));
    }

    [Theory]
    [InlineData(GameFilter.All, "Done,Lost,Open")]
    [InlineData(GameFilter.Incomplete, "Lost,Open")]
    [InlineData(GameFilter.Completed, "Done")]
    [InlineData(GameFilter.LostCompletion, "Lost")]
    public async Task TheFiltersKeepTheMatchingGames(GameFilter filter, string expected)
    {
        var viewModel = await Loaded(
            Game("Done", 2, 2),
            Game("Open", 1, 2),
            Game("Lost", 1, 2, lost: Day(1)));
        viewModel.Filter = filter;

        Assert.Equal(expected.Split(','), Names(viewModel));
    }

    [Fact]
    public async Task TheIgnoredFilterKeepsTheIgnoredGamesWithSearchAndSorting()
    {
        var done = Game("Star Done", 2, 2);
        var open = Game("Star Open", 1, 2);
        var other = Game("Other", 1, 2);
        done.IgnoredInNextToGet = open.IgnoredInNextToGet = other.IgnoredInNextToGet = true;
        var viewModel = await Loaded(done, open, other, Game("Star Kept", 1, 2));
        Assert.Equal(["Other", "Star Done", "Star Kept", "Star Open"], Names(viewModel));

        viewModel.Filter = GameFilter.Ignored;
        Assert.Equal(["Other", "Star Done", "Star Open"], Names(viewModel));

        viewModel.Search = "star";
        viewModel.Sort = GameSort.AchievementsLeft;
        Assert.Equal(["Star Done", "Star Open"], Names(viewModel));
    }

    [Fact]
    public async Task SearchMatchesPartOfTheNameIgnoringCaseAndSpacesAndCombinesWithTheFilter()
    {
        var viewModel = await Loaded(Game("Star Quest", 2, 2), Game("Deep STAR", 1, 2), Game("Other", 1, 2));

        viewModel.Search = "  star ";
        Assert.Equal(["Deep STAR", "Star Quest"], Names(viewModel));

        viewModel.Filter = GameFilter.Incomplete;
        Assert.Equal(["Deep STAR"], Names(viewModel));
    }

    [Fact]
    public async Task SearchAlsoAppliesToTheNoAchievementTab()
    {
        var viewModel = await Loaded(
            new Game { AppId = 90, Name = "Plain", HasAchievements = false },
            new Game { AppId = 91, Name = "Other", HasAchievements = false });
        viewModel.Tab = GameTab.WithoutAchievements;
        viewModel.Filter = GameFilter.Completed;
        viewModel.Search = "pla";

        Assert.Equal(["Plain"], Names(viewModel));
    }

    [Fact]
    public async Task LongListsAreSplitIntoPagesAndAChangeGoesBackToThePageOne()
    {
        var viewModel = await Loaded(
            [.. Enumerable.Range(1, GamesViewModel.PageSize + 5).Select(i => Game($"Game {i:000}", 1, 2))]);

        Assert.Equal(2, viewModel.PageCount);
        Assert.Equal(GamesViewModel.PageSize, viewModel.PageGames.Count);

        viewModel.Page = 2;
        Assert.Equal(5, viewModel.PageGames.Count);
        Assert.Equal(GamesViewModel.PageSize + 5, viewModel.MatchCount);

        viewModel.Sort = GameSort.Completion;
        Assert.Equal(1, viewModel.Page);
    }

    [Fact]
    public async Task APageOutsideTheListIsClampedAndReloadingKeepsTheChoices()
    {
        var viewModel = await Loaded(Game("One", 1, 2));
        viewModel.Page = 7;
        Assert.Equal(1, viewModel.Page);

        viewModel.Filter = GameFilter.Completed;
        await viewModel.LoadAsync(Ct);

        Assert.Equal(GameFilter.Completed, viewModel.Filter);
        Assert.Empty(viewModel.PageGames);
        Assert.Equal(1, viewModel.PageCount);
    }

    [Fact]
    public async Task SortingByLastPlayedSaysSoWhenNoGameHasADate()
    {
        var viewModel = await Loaded(Game("A", 0, 1), Game("B", 1, 1));
        Assert.False(viewModel.ShowNoLastPlayedNotice);

        viewModel.Sort = GameSort.LastPlayed;

        Assert.True(viewModel.ShowNoLastPlayedNotice);
    }

    [Fact]
    public async Task OneDateIsEnoughForNoNotice()
    {
        var viewModel = await Loaded(Game("A", 0, 1), Game("B", 1, 1, played: Day(1)));

        viewModel.Sort = GameSort.LastPlayed;

        Assert.False(viewModel.ShowNoLastPlayedNotice);
    }

    [Fact]
    public async Task PlaytimeSortsMostPlayedFirstThenByName()
    {
        var most = Game("C", 0, 1);
        most.PlaytimeMinutes = 500;
        var some = Game("D", 0, 1);
        some.PlaytimeMinutes = 5;
        var viewModel = await Loaded(Game("B", 0, 1), some, most, Game("A", 0, 1));

        viewModel.Sort = GameSort.Playtime;

        Assert.Equal(["C", "D", "A", "B"], Names(viewModel));
    }

    [Fact]
    public async Task NameOrderIgnoresSurroundingWhitespace()
    {
        var viewModel = await Loaded(Game("Anvil", 0, 1), Game("\u00a0Cave ", 0, 1), Game(" Dock", 0, 1), Game("Bridge", 0, 1));

        Assert.Equal(["Anvil", "Bridge", "\u00a0Cave ", " Dock"], Names(viewModel));
    }

    private static DateTime Day(int day) => new(2026, 1, day, 0, 0, 0, DateTimeKind.Utc);

    private static Game Game(string name, int unlocked, int total, DateTime? played = null, DateTime? lost = null) => new()
    {
        Name = name,
        HasAchievements = true,
        UnlockedAchievements = unlocked,
        TotalAchievements = total,
        LastPlayedAt = played,
        LostCompletionSince = lost,
    };

    private static IEnumerable<string> Names(GamesViewModel viewModel) => viewModel.PageGames.Select(g => g.Name);

    private async Task<GamesViewModel> Loaded(params Game[] games)
    {
        for (var i = 0; i < games.Length; i++)
        {
            games[i].AppId = games[i].AppId == 0 ? i + 1 : games[i].AppId;
        }

        _library.Games = games;
        var viewModel = new GamesViewModel(_library, new FakeProfileSelection(ProfileA));
        await viewModel.LoadAsync(Ct);
        return viewModel;
    }
}
