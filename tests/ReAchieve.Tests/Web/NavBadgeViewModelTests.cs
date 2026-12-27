using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Stores;
using ReAchieve.Web.ViewModels;
using Xunit;

namespace ReAchieve.Tests.Web;

public class NavBadgeViewModelTests
{
    // Fake profile ids are built at runtime so no literal ever looks like a real SteamID64.
    private static readonly string ProfileA = "7656119" + new string('1', 10);

    private static readonly string ProfileB = "7656119" + new string('2', 10);

    private sealed class FakeActiveProfile(string? profileId) : IActiveProfile
    {
        public string? ProfileId { get; } = profileId;
    }

    private sealed class FakeNotificationStore(Dictionary<string, int> unreadByProfile) : INotificationStore
    {
        public List<string> CountedProfiles { get; } = [];

        public Task<int> CountUnreadAsync(string profileId, CancellationToken cancellationToken = default)
        {
            CountedProfiles.Add(profileId);
            return Task.FromResult(unreadByProfile.GetValueOrDefault(profileId));
        }

        public Task AddAsync(string profileId, Notification notification, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Notification>> ListAsync(string profileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task MarkReadAsync(string profileId, long notificationId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task MarkUnreadAsync(string profileId, long notificationId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task AcknowledgeAsync(string profileId, long notificationId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task NoProfileSelected_ShowsNoBadge_AndDoesNotQueryTheStore()
    {
        var store = new FakeNotificationStore(new Dictionary<string, int> { [ProfileA] = 4 });
        var viewModel = new NavBadgeViewModel(store, new FakeActiveProfile(null), new RefreshProgressService());

        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, viewModel.UnreadCount);
        Assert.False(viewModel.ShowBadge);
        Assert.Empty(store.CountedProfiles);
    }

    [Fact]
    public async Task LoadAsync_CountsUnreadOfTheActiveProfileOnly()
    {
        var store = new FakeNotificationStore(new Dictionary<string, int> { [ProfileA] = 3, [ProfileB] = 7 });
        var viewModel = new NavBadgeViewModel(store, new FakeActiveProfile(ProfileA), new RefreshProgressService());

        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(3, viewModel.UnreadCount);
        Assert.True(viewModel.ShowBadge);
        Assert.Equal("3", viewModel.BadgeText);
        Assert.Equal([ProfileA], store.CountedProfiles);
    }

    [Fact]
    public async Task ZeroUnread_HidesTheBadge()
    {
        var store = new FakeNotificationStore(new Dictionary<string, int>());
        var viewModel = new NavBadgeViewModel(store, new FakeActiveProfile(ProfileA), new RefreshProgressService());

        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        Assert.False(viewModel.ShowBadge);
        Assert.Equal(string.Empty, viewModel.BadgeText);
    }

    [Fact]
    public async Task LargeCount_ShowsNinetyNinePlus()
    {
        var store = new FakeNotificationStore(new Dictionary<string, int> { [ProfileA] = 150 });
        var viewModel = new NavBadgeViewModel(store, new FakeActiveProfile(ProfileA), new RefreshProgressService());

        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(150, viewModel.UnreadCount);
        Assert.Equal("99+", viewModel.BadgeText);
    }

    [Fact]
    public async Task LoadAsync_CanBeCalledAgainAfterTheCountChanges()
    {
        var counts = new Dictionary<string, int> { [ProfileA] = 1 };
        var store = new FakeNotificationStore(counts);
        var viewModel = new NavBadgeViewModel(store, new FakeActiveProfile(ProfileA), new RefreshProgressService());
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        counts[ProfileA] = 0;
        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        Assert.False(viewModel.ShowBadge);
    }

    [Fact]
    public async Task Changed_IsRaisedWhenTheCountIsRead()
    {
        var store = new FakeNotificationStore(new Dictionary<string, int> { [ProfileA] = 1 });
        var viewModel = new NavBadgeViewModel(store, new FakeActiveProfile(ProfileA), new RefreshProgressService());
        var changes = 0;
        viewModel.Changed += () => changes++;

        await viewModel.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, changes);
    }

    [Fact]
    public void Watch_AsksForANewCountWhenABulkRefreshEnds()
    {
        var progress = new RefreshProgressService();
        using var viewModel = new NavBadgeViewModel(
            new FakeNotificationStore([]), new FakeActiveProfile(ProfileA), progress);
        var stale = 0;
        viewModel.Stale += () => stale++;
        viewModel.Watch();
        viewModel.Watch();

        using (var run = progress.Start(RefreshMode.Hard))
        {
            run.SetTotal(1);
            Assert.Equal(0, stale);
            run.Finish(RefreshOutcome.Succeeded);
        }

        Assert.Equal(1, stale);
    }

    [Fact]
    public void Dispose_StopsFollowingTheRefresh()
    {
        var progress = new RefreshProgressService();
        var viewModel = new NavBadgeViewModel(
            new FakeNotificationStore([]), new FakeActiveProfile(ProfileA), progress);
        var stale = 0;
        viewModel.Stale += () => stale++;
        viewModel.Watch();
        viewModel.Dispose();

        using var run = progress.Start(RefreshMode.Soft);
        run.Finish(RefreshOutcome.Succeeded);

        Assert.Equal(0, stale);
    }
}
