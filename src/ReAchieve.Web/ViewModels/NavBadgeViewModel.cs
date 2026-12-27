using ReAchieve.Core.Profiles;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Stores;
using ReAchieve.Web.Presentation;

namespace ReAchieve.Web.ViewModels;

/// <summary>
/// The unread count shown on the Notifications link (SPEC 5.6). Counts the active profile's messages, including
/// unacknowledged ones. With no profile selected the count is zero and nothing is queried. Call
/// <see cref="LoadAsync"/> to refresh the count; pages do so after they change messages.
/// </summary>
public sealed class NavBadgeViewModel(
    INotificationStore notifications,
    IActiveProfile activeProfile,
    RefreshProgressService progress) : IDisposable
{
    private IDisposable? _subscription;
    private bool _refreshRunning;
    private int _latestLoad;

    /// <summary>Raised after the count has been read.</summary>
    public event Action? Changed;

    /// <summary>
    /// Raised when a bulk refresh ends, so that the count has to be read again. It arrives on the refresh's thread: a
    /// component must switch to its own context.
    /// </summary>
    public event Action? Stale;

    public int UnreadCount { get; private set; }

    public bool ShowBadge => UnreadCount > 0;

    public string BadgeText => NavBadge.Text(UnreadCount);

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var load = ++_latestLoad;
        var profileId = activeProfile.ProfileId;
        var count = profileId is null
            ? 0
            : await notifications.CountUnreadAsync(profileId, cancellationToken);

        // A later call has newer numbers.
        if (load == _latestLoad)
        {
            UnreadCount = count;
            Changed?.Invoke();
        }
    }

    /// <summary>Starts following the refresh, including the daily one. Calling it again has no effect.</summary>
    public void Watch() => _subscription ??= progress.Subscribe(OnProgress);

    public void Dispose()
    {
        _subscription?.Dispose();
        _subscription = null;
    }

    private void OnProgress(RefreshProgress state)
    {
        var ended = _refreshRunning && !state.IsRunning;
        _refreshRunning = state.IsRunning;
        if (ended)
        {
            Stale?.Invoke();
        }
    }
}
