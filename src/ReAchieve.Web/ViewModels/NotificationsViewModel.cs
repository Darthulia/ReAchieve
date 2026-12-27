using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Stores;

namespace ReAchieve.Web.ViewModels;

/// <summary>
/// What the Notifications page shows and does (SPEC 5.6, 5.7 page 6), for the profile selected in the UI.
/// Register as transient: it follows one visit of the page.
/// <para>
/// Unread messages are the "new" ones; opening the page changes nothing. A normal message becomes read when the user
/// interacts with it or leaves the page. A message that needs acknowledging becomes read only through
/// <see cref="AcknowledgeAsync"/>, also when it was marked unread again.
/// </para>
/// </summary>
public sealed partial class NotificationsViewModel(
    INotificationStore notifications,
    IActiveProfile activeProfile,
    NavBadgeViewModel badge,
    ILogger<NotificationsViewModel> logger)
{
    // Marked unread on this visit: leaving the page must not undo that.
    private readonly HashSet<long> _keptUnread = [];

    private string? _profileId;
    private bool _shown;

    public bool IsLoaded { get; private set; }

    public bool HasProfile => _profileId is not null;

    /// <summary>All messages, newest first.</summary>
    public IReadOnlyList<Notification> Messages { get; private set; } = [];

    public static bool CanAcknowledge(Notification message) => message is { ManualAcknowledge: true, IsRead: false };

    public static bool CanMarkRead(Notification message) => message is { ManualAcknowledge: false, IsRead: false };

    public static bool CanMarkUnread(Notification message) => message.IsRead;

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        _profileId = activeProfile.ProfileId;
        Messages = _profileId is null ? [] : await notifications.ListAsync(_profileId, cancellationToken);
        IsLoaded = true;
    }

    /// <summary>
    /// The user can see the page. A prerendered page is never shown, so disposing it must not mark anything.
    /// </summary>
    public void Shown() => _shown = true;

    /// <summary>The user clicked a message, its link or its "Mark as read" button.</summary>
    public async Task InteractAsync(long notificationId)
    {
        if (_profileId is not { } profileId || Find(notificationId) is not { } message || !CanMarkRead(message))
        {
            return;
        }

        _keptUnread.Remove(notificationId);
        await notifications.MarkReadAsync(profileId, notificationId);
        await ReloadAsync();
    }

    public async Task MarkUnreadAsync(long notificationId)
    {
        if (_profileId is not { } profileId)
        {
            return;
        }

        _keptUnread.Add(notificationId);
        await notifications.MarkUnreadAsync(profileId, notificationId);
        await ReloadAsync();
    }

    public async Task AcknowledgeAsync(long notificationId)
    {
        if (_profileId is not { } profileId)
        {
            return;
        }

        _keptUnread.Remove(notificationId);
        await notifications.AcknowledgeAsync(profileId, notificationId);
        await ReloadAsync();
    }

    /// <summary>
    /// The page is going away: the normal messages it showed become read. It never throws, because nothing is left to
    /// show an error on.
    /// </summary>
    public async Task LeaveAsync()
    {
        if (!_shown || _profileId is not { } profileId)
        {
            return;
        }

        _shown = false;
        try
        {
            foreach (var message in Messages.Where(m => CanMarkRead(m) && !_keptUnread.Contains(m.Id)).ToList())
            {
                await notifications.MarkReadAsync(profileId, message.Id);
            }

            await badge.LoadAsync();
        }
        catch (Exception error)
        {
            LogError(logger, error);
        }
    }

    private Notification? Find(long notificationId) => Messages.FirstOrDefault(m => m.Id == notificationId);

    private async Task ReloadAsync()
    {
        await LoadAsync();
        await badge.LoadAsync();
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Marking messages read on leaving the page failed")]
    private static partial void LogError(ILogger logger, Exception error);
}
