using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Stores;
using ReAchieve.Web.Presentation;

namespace ReAchieve.Web.ViewModels;

/// <summary>
/// The bell in the navigation bar and its popover (SPEC 5.6, 5.7). The bell shows the unread count of the active
/// profile; the popover lists the newest messages, as many as the <c>NotificationPopoverCount</c> setting says, read
/// again each time it opens so a change takes effect without a restart. Opening or closing it marks nothing read.
/// A normal message becomes read when the user interacts with it; one that needs acknowledging only through
/// <see cref="AcknowledgeAsync"/>.
/// </summary>
public sealed class NotificationBellViewModel(
    INotificationStore notifications,
    IActiveProfile activeProfile,
    ISettingsStore settings,
    NavBadgeViewModel badge)
{
    public bool IsOpen { get; private set; }

    /// <summary>The newest messages, newest first; empty while closed.</summary>
    public IReadOnlyList<Notification> Messages { get; private set; } = [];

    public int UnreadCount => badge.UnreadCount;

    public bool ShowBadge => badge.ShowBadge;

    public string BadgeText => badge.BadgeText;

    public bool HasProfile => activeProfile.ProfileId is not null;

    public async Task ToggleAsync(CancellationToken cancellationToken = default)
    {
        if (IsOpen)
        {
            Close();
            return;
        }

        IsOpen = true;
        await LoadAsync(cancellationToken);
    }

    public void Close()
    {
        IsOpen = false;
        Messages = [];
    }

    /// <summary>Reads the list again while it is open, for example after a refresh created messages.</summary>
    public async Task ReloadIfOpenAsync(CancellationToken cancellationToken = default)
    {
        if (IsOpen)
        {
            await LoadAsync(cancellationToken);
        }
    }

    /// <summary>The user clicked a message, its link or its "Mark as read" button.</summary>
    public async Task InteractAsync(long notificationId)
    {
        if (activeProfile.ProfileId is not { } profileId
            || Messages.FirstOrDefault(m => m.Id == notificationId) is not { } message
            || !NotificationsViewModel.CanMarkRead(message))
        {
            return;
        }

        await notifications.MarkReadAsync(profileId, notificationId);
        await ReloadAsync();
    }

    public async Task AcknowledgeAsync(long notificationId)
    {
        if (activeProfile.ProfileId is not { } profileId)
        {
            return;
        }

        await notifications.AcknowledgeAsync(profileId, notificationId);
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        await LoadAsync();
        await badge.LoadAsync();
    }

    private async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        if (activeProfile.ProfileId is not { } profileId)
        {
            Messages = [];
            return;
        }

        var count = (await settings.LoadAsync(cancellationToken)).NotificationPopoverCount;
        var all = await notifications.ListAsync(profileId, cancellationToken);
        Messages = [.. all.Take(count)];
    }
}
