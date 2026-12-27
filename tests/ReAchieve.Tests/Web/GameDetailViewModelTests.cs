using Microsoft.Extensions.Logging.Abstractions;
using ReAchieve.Core.Achievements;
using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;
using ReAchieve.Web.Presentation;
using ReAchieve.Web.ViewModels;
using Xunit;

namespace ReAchieve.Tests.Web;

public class GameDetailViewModelTests
{
    private const int AppId = 42;

    private static readonly string ProfileA = "7656119" + new string('1', 10);

    private readonly FakeGameLibrary _library = new();
    private readonly FakeRefresh _refresh = new();
    private readonly FakeUnreadCount _messages = new();
    private readonly FakeData _data = new();
    private readonly List<int> _badgeCounts = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheListStartsMostCommonFirstAndCanBeTurnedAround()
    {
        Store(
            null,
            Achievement("RARE", unlocked: Day(1), percent: 0.5),
            Achievement("COMMON", percent: 80),
            Achievement("MIDDLE", unlocked: Day(2), percent: 10));
        var viewModel = ViewModel(ProfileA);
        await viewModel.LoadAsync(AppId, Ct);

        Assert.Equal(["COMMON", "MIDDLE", "RARE"], Visible(viewModel));
        viewModel.SortReversed = true;
        Assert.Equal(["RARE", "MIDDLE", "COMMON"], Visible(viewModel));
        viewModel.Sort = AchievementSort.UnlockDate;
        Assert.Equal(["RARE", "MIDDLE", "COMMON"], Visible(viewModel));
    }

    [Fact]
    public async Task TheCheckBoxesAndTheSearchNarrowTheListWithoutRevealingHiddenText()
    {
        Store(
            null,
            Achievement("DONE", unlocked: Day(1), name: "Winner"),
            Achievement("OPEN", name: "Runner", description: "Run far"),
            Achievement("SECRET", hidden: true, name: "Twist", description: "Spoiler"));
        var viewModel = ViewModel(ProfileA);
        await viewModel.LoadAsync(AppId, Ct);

        viewModel.HideCompleted = true;
        Assert.DoesNotContain("DONE", Visible(viewModel));
        viewModel.HideCompleted = false;
        viewModel.HideIncomplete = true;
        Assert.Equal(["DONE"], Visible(viewModel));
        viewModel.HideIncomplete = false;
        viewModel.Search = "run far";
        Assert.Equal(["OPEN"], Visible(viewModel));
        viewModel.Search = "spoiler";
        Assert.Empty(Visible(viewModel));
    }

    private static string[] Visible(GameDetailViewModel viewModel) =>
        [.. viewModel.VisibleAchievements.Select(a => a.Achievement.ApiName)];

    [Fact]
    public async Task NoProfileSelected_QueriesNothing()
    {
        var viewModel = ViewModel(null);

        await viewModel.LoadAsync(AppId, Ct);

        Assert.True(viewModel.IsLoaded);
        Assert.False(viewModel.HasProfile);
        Assert.Null(viewModel.Game);
        Assert.Equal(0, _library.Calls);
    }

    [Fact]
    public async Task AGameThatIsNotStoredIsNotFound()
    {
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(AppId, Ct);

        Assert.True(viewModel.HasProfile);
        Assert.Null(viewModel.Game);
        Assert.Empty(viewModel.Achievements);
    }

    [Fact]
    public async Task AHiddenLockedAchievementHandsOutNoNameOrText()
    {
        Store(
            null,
            Achievement("SECRET_LOCKED", hidden: true, name: "The twist", description: "Spoiler"),
            Achievement("SECRET_DONE", hidden: true, unlocked: Day(1), name: "Found it", description: "Told"));
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(AppId, Ct);

        var locked = viewModel.Achievements.Single(a => a.Achievement.ApiName == "SECRET_LOCKED").Achievement;
        Assert.Null(locked.DisplayName);
        Assert.Null(locked.Description);
        var done = viewModel.Achievements.Single(a => a.Achievement.ApiName == "SECRET_DONE").Achievement;
        Assert.Equal("Found it", done.DisplayName);
        Assert.Equal("Told", done.Description);
    }

    [Fact]
    public async Task UnlockedComeFirstNewestFirstThenLockedByHighestGlobalPercent()
    {
        Store(
            null,
            Achievement("LOCKED_UNKNOWN", name: "A"),
            Achievement("LOCKED_RARE", name: "B", percent: 1.5),
            Achievement("UNLOCKED_OLD", unlocked: Day(1)),
            Achievement("LOCKED_COMMON", name: "C", percent: 80),
            Achievement("UNLOCKED_NEW", unlocked: Day(5)),
            Achievement("UNLOCKED_NO_TIME", isUnlocked: true));
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(AppId, Ct);

        Assert.Equal(
            ["UNLOCKED_NEW", "UNLOCKED_OLD", "UNLOCKED_NO_TIME", "LOCKED_COMMON", "LOCKED_RARE", "LOCKED_UNKNOWN"],
            Order(viewModel));
    }

    [Fact]
    public async Task WithoutGlobalPercentsLockedOnesGoByTheShownNameAndHiddenNamesStayUnused()
    {
        Store(
            null,
            Achievement("Z", name: "Zebra"),
            Achievement("H", hidden: true, name: "Aardvark"),
            Achievement("M", name: "Middle"));
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(AppId, Ct);

        // Shown names: "Hidden achievement", "Middle", "Zebra".
        Assert.Equal(["H", "M", "Z"], Order(viewModel));
        Assert.All(viewModel.Achievements, a => Assert.Null(a.Achievement.GlobalPercent));
    }

    [Fact]
    public async Task AfterALossTheNamesAddedSinceTheLastCompletionAreMarkedAndListedFirst()
    {
        Store(
            Day(3),
            Achievement("OLD", unlocked: Day(1)),
            Achievement("ADDED_LOCKED", name: "New one"),
            Achievement("ADDED_DONE", unlocked: Day(4)));
        CompletedWith("OLD");
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(AppId, Ct);

        Assert.Equal(["ADDED_DONE", "ADDED_LOCKED", "OLD"], Order(viewModel));
        Assert.Equal([true, true, false], viewModel.Achievements.Select(a => a.IsNewSinceLoss));
        Assert.Equal(2, viewModel.NewSinceLossCount);
    }

    [Fact]
    public async Task WithoutTheLostMarkerNothingIsMarkedAsNew()
    {
        Store(null, Achievement("OLD", unlocked: Day(1)), Achievement("ADDED"));
        CompletedWith("OLD");
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(AppId, Ct);

        Assert.DoesNotContain(viewModel.Achievements, a => a.IsNewSinceLoss);
        Assert.Null(viewModel.LossText);
    }

    [Fact]
    public async Task ALossWithoutNewAchievementsSaysSo()
    {
        Store(Day(3), Achievement("OLD"));
        CompletedWith("OLD");
        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(AppId, Ct);

        Assert.Equal(0, viewModel.NewSinceLossCount);
        Assert.Equal("No achievement was added since this game was last at 100%.", viewModel.LossText);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("\n\n")]
    public async Task ALossWithoutAReadableCompletedSnapshotMarksNothing(string? names)
    {
        Store(Day(3), Achievement("OLD"));
        if (names is not null)
        {
            CompletedWith(names);
        }

        var viewModel = ViewModel(ProfileA);

        await viewModel.LoadAsync(AppId, Ct);

        Assert.Equal(0, viewModel.NewSinceLossCount);
        Assert.Null(viewModel.LossText);
    }

    [Fact]
    public async Task ASuccessfulRefreshRefreshesThisGameAndReadsItAgain()
    {
        Store(null, Achievement("OLD"));
        var viewModel = ViewModel(ProfileA);
        await viewModel.LoadAsync(AppId, Ct);
        _refresh.OnRun = () => Store(null, Achievement("OLD"), Achievement("ADDED"));

        await viewModel.RefreshAsync();

        Assert.Equal((ProfileA, AppId), Assert.Single(_refresh.Runs));
        Assert.Equal(2, viewModel.Achievements.Count);
        Assert.Equal(GameDetailViewModel.RefreshedMessage, viewModel.Message);
        Assert.False(viewModel.MessageIsError);
        Assert.False(viewModel.IsRefreshing);
    }

    [Theory]
    [InlineData(true, RefreshOutcome.Failed)]
    [InlineData(true, RefreshOutcome.Aborted)]
    [InlineData(false, RefreshOutcome.Aborted)]
    public async Task ARefreshThatFailsOrIsRefusedShowsWhy(bool started, RefreshOutcome outcome)
    {
        Store(null, Achievement("OLD"));
        var viewModel = ViewModel(ProfileA);
        await viewModel.LoadAsync(AppId, Ct);
        _refresh.Summary = new RefreshSummary(started, outcome, "Because of this.", 0, 0, 0, []);

        await viewModel.RefreshAsync();

        Assert.Equal("Because of this.", viewModel.Message);
        Assert.True(viewModel.MessageIsError);
    }

    [Fact]
    public async Task AnUnexpectedErrorIsShownWithoutItsDetails()
    {
        Store(null, Achievement("OLD"));
        var viewModel = ViewModel(ProfileA);
        await viewModel.LoadAsync(AppId, Ct);
        _refresh.OnRun = () => throw new InvalidOperationException("internal detail");

        await viewModel.RefreshAsync();

        Assert.Equal(GameDetailViewModel.ErrorMessage, viewModel.Message);
        Assert.True(viewModel.MessageIsError);
        Assert.False(viewModel.IsRefreshing);
    }

    [Fact]
    public async Task ASecondClickWhileRefreshingDoesNothing()
    {
        Store(null, Achievement("OLD"));
        var viewModel = ViewModel(ProfileA);
        await viewModel.LoadAsync(AppId, Ct);
        var gate = new TaskCompletionSource<RefreshSummary>();
        _refresh.Pending = gate.Task;

        var first = viewModel.RefreshAsync();
        Assert.True(viewModel.IsRefreshing);
        await viewModel.RefreshAsync();
        gate.SetResult(_refresh.Summary);
        await first;

        Assert.Single(_refresh.Runs);
    }

    [Fact]
    public async Task ARefreshFromThePageReadsTheBadgeAgain()
    {
        Store(null, Achievement("OLD"));
        var viewModel = ViewModel(ProfileA);
        await viewModel.LoadAsync(AppId, Ct);
        _refresh.OnRun = () => _messages.Unread = 2;

        await viewModel.RefreshAsync();

        Assert.Equal([2], _badgeCounts);
    }

    [Fact]
    public async Task LoadingAnotherGameDropsTheOldMessage()
    {
        Store(null, Achievement("OLD"));
        var viewModel = ViewModel(ProfileA);
        await viewModel.LoadAsync(AppId, Ct);
        await viewModel.RefreshAsync();

        await viewModel.LoadAsync(AppId + 1, Ct);

        Assert.Null(viewModel.Message);
        Assert.Null(viewModel.Game);
    }

    [Fact]
    public async Task LoadedDisplayDataIsShown()
    {
        Store(null, Achievement("OLD"));
        var viewModel = ViewModel(ProfileA);
        await viewModel.LoadAsync(AppId, Ct);
        _library.Details!.Game.TotalAchievements = 1;
        _data.OnSchema = () => Store(null, Achievement("OLD", name: "Loaded"));

        await viewModel.LoadDisplayDataAsync();

        Assert.Equal("Loaded", Assert.Single(viewModel.Achievements).Achievement.DisplayName);
    }

    private sealed class FakeData : IAchievementData
    {
        public Action? OnSchema { get; set; }

        public Task<bool> EnsureSchemaAsync(string profileId, int appId, CancellationToken cancellationToken = default)
        {
            OnSchema?.Invoke();
            return Task.FromResult(OnSchema is not null);
        }

        public Task<int> EnsureGlobalPercentsAsync(
            string profileId, IReadOnlyCollection<int> appIds, IProgress<(int Done, int Total)>? progress = null,
            CancellationToken cancellationToken = default) => Task.FromResult(0);
    }

    private GameDetailViewModel ViewModel(string? profileId)
    {
        var profile = new FakeProfileSelection(profileId);
        var badge = new NavBadgeViewModel(_messages, profile, new RefreshProgressService());
        badge.Changed += () => _badgeCounts.Add(badge.UnreadCount);
        var marks = new MarkStore(_library);
        var marking = new ManualLostCompletionService(
            marks, new GameDetectionService(marks, TimeProvider.System), TimeProvider.System);
        return new(
            _library, _refresh, profile, badge, _data, new DefaultSettings(), marking, marks,
            NullLogger<GameDetailViewModel>.Instance);
    }

    [Fact]
    public async Task AGameMarkedByHandClaimsNoAddedAchievementsAndCanBeUnmarked()
    {
        Store(null, Achievement("ACH_A", Day(1)), Achievement("ACH_B"));
        CompletedWith(ApiNameSet.Encode(["ACH_A"]));
        var game = _library.Details!.Game;
        (game.HasAchievements, game.TotalAchievements, game.UnlockedAchievements) = (true, 2, 1);
        var viewModel = ViewModel(ProfileA);
        await viewModel.LoadAsync(AppId, Ct);
        Assert.True(viewModel.CanMarkLost);

        await viewModel.MarkLostAsync();

        Assert.NotNull(viewModel.Game!.LostCompletionSince);
        Assert.True(viewModel.CanUnmarkLost);
        Assert.False(viewModel.CanMarkLost);
        Assert.Null(viewModel.LossText);
        Assert.Equal(0, viewModel.NewSinceLossCount);

        await viewModel.UnmarkLostAsync();

        Assert.Null(viewModel.Game!.LostCompletionSince);
        Assert.True(viewModel.CanMarkLost);
    }

    [Fact]
    public async Task AGameCanBeIgnoredInNextToGetAndShownAgain()
    {
        Store(null, Achievement("ACH_A"));
        _library.Details!.Game.HasAchievements = true;
        var viewModel = ViewModel(ProfileA);
        await viewModel.LoadAsync(AppId, Ct);
        Assert.True(viewModel.CanIgnore);

        await viewModel.ToggleIgnoredAsync();

        Assert.True(viewModel.Game!.IgnoredInNextToGet);

        await viewModel.ToggleIgnoredAsync();

        Assert.False(viewModel.Game!.IgnoredInNextToGet);
    }

    /// <summary>Reads and writes the marker and ignore flag of the game in the fake library.</summary>
    private sealed class MarkStore(FakeGameLibrary library) : IGameStore
    {
        public Task<StoredGame?> FindAsync(string profileId, int appId, CancellationToken cancellationToken = default) =>
            Task.FromResult(library.Details?.Game.AppId == appId
                ? new StoredGame(library.Details.Game, null, WasEverCompleted: false)
                : null);

        public Task SetLostCompletionAsync(
            string profileId, int appId, DateTime? sinceUtc, bool byHand, CancellationToken cancellationToken = default)
        {
            library.Details!.Game.LostCompletionSince = sinceUtc;
            library.Details.Game.LostCompletionByHand = byHand;
            return Task.CompletedTask;
        }

        public Task SetIgnoredInNextToGetAsync(
            string profileId, int appId, bool ignored, CancellationToken cancellationToken = default)
        {
            library.Details!.Game.IgnoredInNextToGet = ignored;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyCollection<int>> ListAppIdsAsync(string profileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyCollection<IncompleteGame>> ListIncompleteGamesAsync(
            string profileId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task UpdatePlaytimeAtFetchAsync(
            string profileId, IReadOnlyCollection<OwnedGame> fetched, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyCollection<int>> ListCheckedSinceAsync(
            string profileId, DateTime sinceUtc, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SaveAsync(string profileId, GameDetectionResult result, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task UpdatePlayAsync(
            string profileId, IReadOnlyCollection<OwnedGame> owned, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task UpdateRecentPlaytimeAsync(
            string profileId, IReadOnlyCollection<OwnedGame> owned, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class DefaultSettings : ISettingsStore
    {
        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(new AppSettings());

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ResetAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private static DateTime Day(int day) => new(2026, 1, day, 0, 0, 0, DateTimeKind.Utc);

    private static IEnumerable<string> Order(GameDetailViewModel viewModel) =>
        viewModel.Achievements.Select(a => a.Achievement.ApiName);

    private static GameAchievement Achievement(
        string apiName,
        DateTime? unlocked = null,
        bool isUnlocked = false,
        bool hidden = false,
        string? name = null,
        string? description = null,
        double? percent = null) => new()
        {
            AppId = AppId,
            ApiName = apiName,
            Unlocked = isUnlocked || unlocked is not null,
            UnlockedAt = unlocked,
            Hidden = hidden,
            DisplayName = name,
            Description = description,
            GlobalPercent = percent,
        };

    private void Store(DateTime? lost, params GameAchievement[] achievements) =>
        _library.Details = new GameDetails(
            new Game { AppId = AppId, Name = "Game", LostCompletionSince = lost, Achievements = [.. achievements] },
            _library.Details?.LastCompletedSnapshot);

    private void CompletedWith(string apiNames) =>
        _library.Details = _library.Details! with
        {
            LastCompletedSnapshot = new GameSnapshot { AppId = AppId, ApiNames = apiNames, Completed = true },
        };

    private sealed class FakeRefresh : IRefreshService
    {
        public RefreshSummary Summary { get; set; } = new(true, RefreshOutcome.Succeeded, null, 1, 0, 0, []);

        public Task<RefreshSummary>? Pending { get; set; }

        public Action? OnRun { get; set; }

        public List<(string ProfileId, int AppId)> Runs { get; } = [];

        public Task<RefreshSummary> RunGameAsync(string profileId, int appId, CancellationToken cancellationToken = default)
        {
            Runs.Add((profileId, appId));
            OnRun?.Invoke();
            return Pending ?? Task.FromResult(Summary);
        }

        public Task<RefreshSummary> RunHardAsync(string profileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RefreshSummary> RunDailyAsync(
            string profileId, bool failureAlreadyReported, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RefreshSummary> RunRetryAsync(string profileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RefreshSummary> RunSoftAsync(string profileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
