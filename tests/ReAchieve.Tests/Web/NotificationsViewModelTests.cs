using Microsoft.Extensions.Logging.Abstractions;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Notifications;
using ReAchieve.Core.Refresh;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Tests.Persistence;
using ReAchieve.Web.ViewModels;
using Xunit;

namespace ReAchieve.Tests.Web;

// The read and unread rules of SPEC 5.6 as the Notifications page applies them, on the real store.
public sealed class NotificationsViewModelTests : IDisposable
{
    private static readonly string A = TestDatabase.ProfileA;

    private readonly TestDatabase _database = new();
    private readonly NotificationStore _store;

    public NotificationsViewModelTests()
    {
        _database.AddProfiles(A, TestDatabase.ProfileB);
        _store = new NotificationStore(_database.Factory, TimeProvider.System);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task NoProfile_ShowsNothing()
    {
        await Add("normal");
        var (page, badge) = Page(null);

        await page.LoadAsync(Ct);
        page.Shown();
        await page.LeaveAsync();

        Assert.True(page.IsLoaded);
        Assert.False(page.HasProfile);
        Assert.Empty(page.Messages);
        Assert.False(badge.ShowBadge);
        Assert.False((await Single()).IsRead);
    }

    [Fact]
    public async Task OpeningThePageKeepsUnreadMessagesUnread()
    {
        await Add("normal");
        var (page, _) = Page(A);

        await page.LoadAsync(Ct);
        page.Shown();

        Assert.False(Assert.Single(page.Messages).IsRead);
        Assert.False((await Single()).IsRead);
    }

    [Fact]
    public async Task LeavingThePageMarksNormalMessagesRead_AndUpdatesTheBadge()
    {
        await Add("one");
        await Add("two", NotificationType.RefreshFinished);
        var (page, badge) = await Open();
        await badge.LoadAsync(Ct);
        Assert.Equal(2, badge.UnreadCount);

        await page.LeaveAsync();

        Assert.Equal(0, await _store.CountUnreadAsync(A, Ct));
        Assert.Equal(0, badge.UnreadCount);
    }

    [Theory]
    [InlineData(NotificationType.LostCompletion)]
    [InlineData(NotificationType.NoAchievementGameGainedAchievements)]
    public async Task LeavingThePageNeverMarksAManualMessageRead(NotificationType type)
    {
        await Add("manual", type);
        await Add("normal");
        var (page, badge) = await Open();

        await page.LeaveAsync();

        var manual = (await _store.ListAsync(A, Ct)).Single(n => n.Title == "manual");
        Assert.False(manual.IsRead);
        Assert.Null(manual.AcknowledgedAt);
        Assert.Equal(1, await _store.CountUnreadAsync(A, Ct));
        Assert.Equal(1, badge.UnreadCount);
    }

    [Fact]
    public async Task APageThatWasNeverShownMarksNothingWhenDisposed()
    {
        // Prerendering loads and disposes a page that nobody has seen.
        await Add("normal");
        var (page, _) = Page(A);
        await page.LoadAsync(Ct);

        await page.LeaveAsync();

        Assert.False((await Single()).IsRead);
    }

    [Fact]
    public async Task AMessageThatArrivedAfterThePageWasReadStaysUnread()
    {
        await Add("seen");
        var (page, _) = await Open();
        await Add("late");

        await page.LeaveAsync();

        var late = (await _store.ListAsync(A, Ct)).Single(n => n.Title == "late");
        Assert.False(late.IsRead);
    }

    [Fact]
    public async Task InteractingWithANormalMessageMarksOnlyThatOneRead()
    {
        var first = await Add("first");
        await Add("second");
        var (page, badge) = await Open();

        await page.InteractAsync(first);

        Assert.True(page.Messages.Single(n => n.Id == first).IsRead);
        Assert.False(page.Messages.Single(n => n.Id != first).IsRead);
        Assert.Equal(1, badge.UnreadCount);
    }

    [Fact]
    public async Task InteractingWithAManualMessageLeavesItUnread()
    {
        var id = await Add("manual", NotificationType.LostCompletion);
        var (page, badge) = await Open();
        await badge.LoadAsync(Ct);

        await page.InteractAsync(id);

        Assert.False((await Single()).IsRead);
        Assert.Equal(1, badge.UnreadCount);
    }

    [Fact]
    public async Task AcknowledgeMarksAManualMessageRead()
    {
        var id = await Add("manual", NotificationType.LostCompletion);
        var (page, badge) = await Open();

        await page.AcknowledgeAsync(id);

        var message = Assert.Single(page.Messages);
        Assert.True(message.IsRead);
        Assert.NotNull(message.AcknowledgedAt);
        Assert.Equal(0, badge.UnreadCount);
    }

    [Fact]
    public async Task AMessageMarkedUnreadStaysUnreadWhenThePageIsLeft()
    {
        var id = await Add("normal");
        await _store.MarkReadAsync(A, id, Ct);
        var (page, badge) = await Open();

        await page.MarkUnreadAsync(id);
        Assert.False(Assert.Single(page.Messages).IsRead);
        Assert.Equal(1, badge.UnreadCount);
        await page.LeaveAsync();

        Assert.False((await Single()).IsRead);
    }

    [Fact]
    public async Task InteractingAgainAfterMarkingUnreadMarksItRead()
    {
        var id = await Add("normal");
        var (page, _) = await Open();
        await page.MarkUnreadAsync(id);

        await page.InteractAsync(id);
        await page.LeaveAsync();

        Assert.True((await Single()).IsRead);
    }

    [Fact]
    public async Task TheNextVisitMarksAMessageReadThatWasMarkedUnreadEarlier()
    {
        var id = await Add("normal");
        var (first, _) = await Open();
        await first.MarkUnreadAsync(id);
        await first.LeaveAsync();

        var (second, _) = await Open();
        await second.LeaveAsync();

        Assert.True((await Single()).IsRead);
    }

    [Fact]
    public async Task AnAcknowledgedMessageMarkedUnreadNeedsAcknowledgingAgain()
    {
        var id = await Add("manual", NotificationType.LostCompletion);
        var (page, _) = await Open();
        await page.AcknowledgeAsync(id);

        await page.MarkUnreadAsync(id);
        await page.InteractAsync(id);
        await page.LeaveAsync();

        var (again, _) = await Open();
        await again.LeaveAsync();
        Assert.False((await Single()).IsRead);

        await again.AcknowledgeAsync(id);
        Assert.True((await Single()).IsRead);
    }

    [Fact]
    public async Task MessagesOfAnotherProfileAreNeitherShownNorChanged()
    {
        await _store.AddAsync(
            TestDatabase.ProfileB,
            NotificationFactory.Create(NotificationType.RefreshFinished, "b", "x", DateTime.UtcNow),
            Ct);
        var (page, _) = await Open();

        await page.LeaveAsync();

        Assert.Empty(page.Messages);
        Assert.Equal(1, await _store.CountUnreadAsync(TestDatabase.ProfileB, Ct));
    }

    private (NotificationsViewModel Page, NavBadgeViewModel Badge) Page(string? profileId)
    {
        var profile = new FakeProfileSelection(profileId);
        var badge = new NavBadgeViewModel(_store, profile, new RefreshProgressService());
        return (new NotificationsViewModel(_store, profile, badge, NullLogger<NotificationsViewModel>.Instance), badge);
    }

    private async Task<(NotificationsViewModel Page, NavBadgeViewModel Badge)> Open()
    {
        var opened = Page(A);
        await opened.Page.LoadAsync(Ct);
        opened.Page.Shown();
        return opened;
    }

    private async Task<long> Add(string title, NotificationType type = NotificationType.CompletionRegained)
    {
        var notification = NotificationFactory.Create(type, title, "text", DateTime.UtcNow);
        await _store.AddAsync(A, notification, Ct);
        return notification.Id;
    }

    private async Task<Notification> Single() => Assert.Single(await _store.ListAsync(A, Ct));
}
