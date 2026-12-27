using ReAchieve.Core.Configuration;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Stores;
using ReAchieve.Web.Presentation;
using ReAchieve.Web.Setup;
using ReAchieve.Web.ViewModels;
using Xunit;

namespace ReAchieve.Tests.Web;

public class HomeViewModelTests
{
    private static readonly string ProfileA = "7656119" + new string('1', 10);

    private readonly FakeLibrary _library = new();
    private readonly FakeRefreshLog _log = new();
    private readonly FakeCredentials _credentials = new();
    private readonly Refresh.FakeClock _clock = new() { Now = new DateTimeOffset(2026, 5, 20, 12, 0, 0, TimeSpan.Zero) };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HomeViewModel ViewModel(string? profileId) =>
        new(
            _library,
            _log,
            new FakeActiveProfile(profileId),
            new SetupStatusService(_credentials),
            _clock);

    [Fact]
    public async Task NoProfileSelected_QueriesNothing()
    {
        var viewModel = ViewModel(null);

        await viewModel.LoadAsync(Ct);

        Assert.True(viewModel.IsLoaded);
        Assert.False(viewModel.HasProfile);
        Assert.Empty(viewModel.LostGames);
        Assert.Equal(0, _library.Calls + _log.Calls);
    }

    [Fact]
    public async Task AKeyThatCannotBeUsedIsReported()
    {
        var viewModel = ViewModel(null);
        await viewModel.LoadAsync(Ct);
        Assert.True(viewModel.IsKeyMissing);

        _credentials.Key = SecretResolution.Valid(new string('a', 32), "test");
        await viewModel.LoadAsync(Ct);
        Assert.False(viewModel.IsKeyMissing);
    }

    [Fact]
    public async Task ASelectedProfileThatIsNotInTheListShowsTheEmptyState()
    {
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(Ct);

        Assert.False(viewModel.HasProfile);
        Assert.Equal(0, _log.Calls);
    }

    [Fact]
    public async Task AnEmptyDatabaseShowsZerosNoPercentAndNeverChecked()
    {
        _library.Overview = Overview(games: 0, unlocked: 0, total: 0);
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(Ct);

        Assert.True(viewModel.HasProfile);
        Assert.Equal(0, viewModel.GameCount);
        Assert.Equal("No achievements", viewModel.CompletionText);
        Assert.Equal("never", viewModel.LastFullCheckText);
        Assert.Empty(viewModel.LostGames);
    }

    [Fact]
    public async Task ItShowsTheProfileSummaryWithTheRoundingRule()
    {
        _library.Overview = Overview(games: 12, completed: 3, unlocked: 9996, total: 10000);
        var finished = new DateTime(2026, 5, 10, 8, 30, 0, DateTimeKind.Utc);
        _log.LastHard = new RefreshLog { StartedAt = finished.AddMinutes(-5), FinishedAt = finished };
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(Ct);

        Assert.Equal("Fake name", viewModel.Name);
        Assert.Equal("https://example.invalid/a.jpg", viewModel.AvatarUrl);
        Assert.Equal(12, viewModel.GameCount);
        Assert.Equal("3 of 12", viewModel.CompletedGamesText);
        Assert.Equal(10000, viewModel.TotalAchievements);
        Assert.Equal("9996 of 10000 (99.9%)", viewModel.CompletionText);
        Assert.Equal(LocalTime.Show(finished), viewModel.LastFullCheckText);
    }

    [Fact]
    public async Task ItShowsTheLostGames()
    {
        var lost = new Game { AppId = 7, Name = "Lost one", LostCompletionSince = DateTime.UtcNow };
        _library.Overview = Overview(games: 1, unlocked: 1, total: 2, lost);
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(Ct);

        Assert.Same(lost, Assert.Single(viewModel.LostGames));
    }

    [Fact]
    public async Task ItShowsRecentlyPlayedGamesAndWhenTheyWereRead()
    {
        var readAt = new DateTime(2026, 5, 19, 8, 0, 0, DateTimeKind.Utc);
        var played = new Game { AppId = 1, RecentPlaytimeMinutes = 90, RecentPlaytimeReadAt = readAt };
        _library.Overview = Overview(games: 1, unlocked: 0, total: 0) with { RecentGames = [played] };
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(Ct);

        Assert.Same(played, Assert.Single(viewModel.RecentGames));
        Assert.Equal(LocalTime.Show(readAt), viewModel.RecentReadText);
    }

    [Fact]
    public async Task APlaytimeReadMoreThanTwoWeeksAgoIsNotShownAsRecent()
    {
        var old = new Game { AppId = 1, RecentPlaytimeMinutes = 90, RecentPlaytimeReadAt = _clock.Now.UtcDateTime.AddDays(-15) };
        _library.Overview = Overview(games: 1, unlocked: 0, total: 0) with { RecentGames = [old] };
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(Ct);

        Assert.Empty(viewModel.RecentGames);
        Assert.Null(viewModel.RecentReadText);
    }

    private static LibraryOverview Overview(int games, int unlocked, int total, params Game[] lost) =>
        Overview(games, completed: 0, unlocked, total, lost);

    private static LibraryOverview Overview(int games, int completed, int unlocked, int total, params Game[] lost) => new(
        new Profile { ProfileId = ProfileA, PersonaName = "Fake name", AvatarUrl = "https://example.invalid/a.jpg" },
        games,
        completed,
        unlocked,
        total,
        lost,
        []);

    private sealed class FakeCredentials : ISteamCredentialResolver
    {
        public SecretResolution Key { get; set; } = SecretResolution.NotSet;

        public SecretResolution ResolveApiKey() => Key;

        public SecretResolution ResolveSteamId() => SecretResolution.NotSet;
    }

    private sealed class FakeActiveProfile(string? profileId) : IActiveProfile
    {
        public string? ProfileId { get; } = profileId;
    }

    private sealed class FakeLibrary : ILibraryQuery
    {
        public LibraryOverview? Overview { get; set; }

        public int Calls { get; private set; }

        public Task<LibraryOverview?> FindOverviewAsync(string profileId, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(Overview);
        }

        public Task<IReadOnlyList<Game>> ListGamesAsync(string profileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<GameDetails?> FindGameAsync(
            string profileId, int appId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeRefreshLog : IRefreshLogStore
    {
        public RefreshLog? LastHard { get; set; }

        public int Calls { get; private set; }

        public Task<RefreshLog?> FindLastSuccessfulHardAsync(string profileId, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(LastHard);
        }

        public Task<long> StartAsync(string profileId, RefreshMode mode, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task FinishAsync(
            string profileId, long refreshId, RefreshLogResult result, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IReadOnlyList<RefreshLog> Rows { get; set; } = [];

        public Task<IReadOnlyList<RefreshLog>> ListAsync(string profileId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Rows);

        public Task<RefreshLog?> FindLastFinishedHardAsync(
            string profileId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
