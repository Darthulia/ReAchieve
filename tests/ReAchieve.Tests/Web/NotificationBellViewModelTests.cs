using ReAchieve.Core.Domain;
using ReAchieve.Core.Notifications;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Stores;
using ReAchieve.Web.ViewModels;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Tests.Persistence;
using Xunit;

namespace ReAchieve.Tests.Web;

// The bell and its popover (SPEC 5.6, 5.7), on the real notification store.
public sealed class NotificationBellViewModelTests : IDisposable
{
    private static readonly string A = TestDatabase.ProfileA;

    private readonly TestDatabase _database = new();
    private readonly NotificationStore _store;
    private readonly FakeSettings _settings = new();

    public NotificationBellViewModelTests()
    {
        _database.AddProfiles(A, TestDatabase.ProfileB);
        _store = new NotificationStore(_database.Factory, TimeProvider.System);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task OpeningListsTheNewestMessagesUpToTheSetting_AndMarksNothingRead()
    {
        for (var i = 1; i <= 8; i++)
        {
            await Add($"m{i}");
        }

        var (bell, badge) = Bell(A);
        await badge.LoadAsync(Ct);

        await bell.ToggleAsync(Ct);

        Assert.True(bell.IsOpen);
        Assert.Equal(["m8", "m7", "m6", "m5", "m4"], bell.Messages.Select(m => m.Title));
        Assert.Equal(8, bell.UnreadCount);
        Assert.All(await _store.ListAsync(A, Ct), m => Assert.False(m.IsRead));
    }

    [Fact]
    public async Task ACountChangeTakesEffectOnTheNextOpen()
    {
        for (var i = 1; i <= 4; i++)
        {
            await Add($"m{i}");
        }

        var (bell, _) = Bell(A);
        _settings.Value = new AppSettings { NotificationPopoverCount = 2 };
        await bell.ToggleAsync(Ct);
        Assert.Equal(2, bell.Messages.Count);

        bell.Close();
        _settings.Value = new AppSettings { NotificationPopoverCount = 3 };
        await bell.ToggleAsync(Ct);

        Assert.Equal(3, bell.Messages.Count);
    }

    [Fact]
    public async Task ClosingOrTogglingAgainMarksNothingRead()
    {
        await Add("one");
        var (bell, _) = Bell(A);

        await bell.ToggleAsync(Ct);
        await bell.ToggleAsync(Ct);

        Assert.False(bell.IsOpen);
        Assert.Empty(bell.Messages);
        Assert.All(await _store.ListAsync(A, Ct), m => Assert.False(m.IsRead));
    }

    [Fact]
    public async Task InteractingMarksANormalMessageRead_AndTheCountFalls()
    {
        var id = await Add("normal");
        var (bell, badge) = Bell(A);
        await badge.LoadAsync(Ct);
        await bell.ToggleAsync(Ct);

        await bell.InteractAsync(id);

        Assert.True(Assert.Single(bell.Messages).IsRead);
        Assert.Equal(0, bell.UnreadCount);
        Assert.False(bell.ShowBadge);
    }

    [Fact]
    public async Task AManualAcknowledgeMessageStaysUnreadUntilAcknowledged()
    {
        var id = await Add("lost", NotificationType.LostCompletion);
        var (bell, badge) = Bell(A);
        await badge.LoadAsync(Ct);
        await bell.ToggleAsync(Ct);
        Assert.True(Assert.Single(bell.Messages).ManualAcknowledge);

        await bell.InteractAsync(id);
        Assert.False(Assert.Single(bell.Messages).IsRead);
        Assert.Equal(1, bell.UnreadCount);

        await bell.AcknowledgeAsync(id);
        Assert.True(Assert.Single(bell.Messages).IsRead);
        Assert.Equal(0, bell.UnreadCount);
    }

    [Fact]
    public async Task OnlyTheActiveProfilesMessagesAreListed()
    {
        await Add("mine");
        await _store.AddAsync(
            TestDatabase.ProfileB, NotificationFactory.Create(NotificationType.CompletionRegained, "other", "t", DateTime.UtcNow), Ct);
        var (bell, _) = Bell(A);

        await bell.ToggleAsync(Ct);

        Assert.Equal("mine", Assert.Single(bell.Messages).Title);
    }

    [Fact]
    public async Task NoProfile_OpensEmpty()
    {
        var (bell, _) = Bell(null);

        await bell.ToggleAsync(Ct);

        Assert.True(bell.IsOpen);
        Assert.False(bell.HasProfile);
        Assert.Empty(bell.Messages);
    }

    private (NotificationBellViewModel Bell, NavBadgeViewModel Badge) Bell(string? profileId)
    {
        var profile = new FakeProfileSelection(profileId);
        var badge = new NavBadgeViewModel(_store, profile, new RefreshProgressService());
        return (new NotificationBellViewModel(_store, profile, _settings, badge), badge);
    }

    private async Task<long> Add(string title, NotificationType type = NotificationType.CompletionRegained)
    {
        var notification = NotificationFactory.Create(type, title, "text", DateTime.UtcNow);
        await _store.AddAsync(A, notification, Ct);
        return notification.Id;
    }

    private sealed class FakeSettings : ISettingsStore
    {
        public AppSettings Value { get; set; } = new();

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Value with { });

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ResetAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
