using ReAchieve.Core.Domain;
using ReAchieve.Infrastructure.Persistence;
using Xunit;

namespace ReAchieve.Tests.Persistence;

/// <summary>The numbers of the Home page, read from the stored games of one profile (#30).</summary>
public sealed class LibraryQueryTests : IDisposable
{
    private static readonly string A = TestDatabase.ProfileA;
    private static readonly string B = TestDatabase.ProfileB;

    private readonly TestDatabase _database = new();
    private readonly LibraryQuery _query;

    public LibraryQueryTests() => _query = new LibraryQuery(_database.Factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task AProfileThatIsNotInTheListHasNoOverview()
    {
        Assert.Null(await _query.FindOverviewAsync(A, Ct));
    }

    [Fact]
    public async Task AProfileWithoutGamesHasZeroEverything()
    {
        _database.AddProfiles(A);

        var overview = await _query.FindOverviewAsync(A, Ct);

        Assert.NotNull(overview);
        Assert.Equal(A, overview.Profile.ProfileId);
        Assert.Equal(0, overview.GameCount);
        Assert.Equal(0, overview.UnlockedAchievements);
        Assert.Equal(0, overview.TotalAchievements);
        Assert.Empty(overview.LostCompletionGames);
    }

    [Fact]
    public async Task ItCountsEveryGameAndSumsTheAchievementsOfThisProfile()
    {
        _database.AddProfiles(A, B);
        Add(A, Game(1, "One", unlocked: 3, total: 4), Game(2, "Two", unlocked: 1, total: 6));
        Add(A, new Game { AppId = 3, Name = "Plain", HasAchievements = false });
        Add(B, Game(9, "Other profile", unlocked: 0, total: 100, lost: Day(1)));

        var overview = await _query.FindOverviewAsync(A, Ct);

        Assert.NotNull(overview);
        Assert.Equal(3, overview.GameCount);
        Assert.Equal(4, overview.UnlockedAchievements);
        Assert.Equal(10, overview.TotalAchievements);
        Assert.Empty(overview.LostCompletionGames);
    }

    [Fact]
    public async Task LostCompletionGamesComeNewestFirstAndOnlyFromThisProfile()
    {
        _database.AddProfiles(A, B);
        Add(A, Game(1, "Older", 1, 2, Day(1)), Game(2, "Fine", 2, 2), Game(3, "Newer", 1, 2, Day(2)));
        Add(B, Game(4, "Other profile", 1, 2, Day(3)));

        var overview = await _query.FindOverviewAsync(A, Ct);

        Assert.NotNull(overview);
        Assert.Equal(["Newer", "Older"], overview.LostCompletionGames.Select(g => g.Name));
    }

    [Fact]
    public async Task TheGameListHasEveryGameOfThisProfileOnly()
    {
        _database.AddProfiles(A, B);
        Add(A, Game(1, "One", 1, 2), new Game { AppId = 2, Name = "Plain", HasAchievements = false });
        Add(B, Game(3, "Other profile", 1, 2));

        var games = await _query.ListGamesAsync(A, Ct);

        Assert.Equal([1, 2], games.Select(g => g.AppId).Order());
    }

    [Fact]
    public async Task AGameOfAnotherProfileOrAnUnknownGameIsNotFound()
    {
        _database.AddProfiles(A, B);
        Add(B, Game(3, "Other profile", 1, 2));

        Assert.Null(await _query.FindGameAsync(A, 3, Ct));
        Assert.Null(await _query.FindGameAsync(A, 99, Ct));
    }

    [Fact]
    public async Task AGameComesWithItsAchievementsAndTheNewestCompletedSnapshot()
    {
        _database.AddProfiles(A, B);
        var game = Game(1, "One", 1, 2);
        game.Achievements.Add(new GameAchievement { ProfileId = A, AppId = 1, ApiName = "FIRST", Unlocked = true });
        game.Achievements.Add(new GameAchievement { ProfileId = A, AppId = 1, ApiName = "SECOND" });
        Add(A, game);
        AddSnapshots(
            A,
            Snapshot(1, "OLD", completed: true),
            Snapshot(1, "FIRST", completed: true),
            Snapshot(1, "FIRST\nSECOND", completed: false));
        Add(B, Game(1, "Same app, other profile", 1, 1));
        AddSnapshots(B, Snapshot(1, "FOREIGN", completed: true));

        var details = await _query.FindGameAsync(A, 1, Ct);

        Assert.NotNull(details);
        Assert.Equal(["FIRST", "SECOND"], details.Game.Achievements.Select(a => a.ApiName).Order());
        Assert.Equal("FIRST", details.LastCompletedSnapshot?.ApiNames);
    }

    [Fact]
    public async Task AGameNeverCompletedHasNoCompletedSnapshot()
    {
        _database.AddProfiles(A);
        Add(A, Game(1, "One", 1, 2));
        AddSnapshots(A, Snapshot(1, "FIRST\nSECOND", completed: false));

        var details = await _query.FindGameAsync(A, 1, Ct);

        Assert.NotNull(details);
        Assert.Null(details.LastCompletedSnapshot);
    }

    private static GameSnapshot Snapshot(int appId, string names, bool completed) =>
        new() { AppId = appId, ApiNames = names, Completed = completed, TakenAt = Day(1) };

    private void AddSnapshots(string profileId, params GameSnapshot[] snapshots)
    {
        using var context = _database.Factory.CreateForProfile(profileId);
        foreach (var snapshot in snapshots)
        {
            snapshot.ProfileId = profileId;
            context.GameSnapshots.Add(snapshot);
            context.SaveChanges();
        }
    }

    private static DateTime Day(int day) => new(2026, 1, day, 0, 0, 0, DateTimeKind.Utc);

    private static Game Game(int appId, string name, int unlocked, int total, DateTime? lost = null) => new()
    {
        AppId = appId,
        Name = name,
        HasAchievements = true,
        UnlockedAchievements = unlocked,
        TotalAchievements = total,
        LostCompletionSince = lost,
    };

    private void Add(string profileId, params Game[] games)
    {
        using var context = _database.Factory.CreateForProfile(profileId);
        foreach (var game in games)
        {
            game.ProfileId = profileId;
            context.Games.Add(game);
        }

        context.SaveChanges();
    }
}
