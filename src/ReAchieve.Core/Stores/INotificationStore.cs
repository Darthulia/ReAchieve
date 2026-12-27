using ReAchieve.Core.Domain;

namespace ReAchieve.Core.Stores;

/// <summary>
/// Stored messages of one profile (SPEC 5.6). Every call names its profile (a SteamID64) and reads or writes only
/// that profile's messages. A message id of another profile is never changed. Messages are never deleted.
/// </summary>
public interface INotificationStore
{
    /// <summary>Stores a new message, normally built by <c>NotificationFactory</c>.</summary>
    Task AddAsync(string profileId, Notification notification, CancellationToken cancellationToken = default);

    /// <summary>All messages, newest first.</summary>
    Task<IReadOnlyList<Notification>> ListAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>Number of unread messages, including unacknowledged ones.</summary>
    Task<int> CountUnreadAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>Has no effect on a manual-acknowledge message that is not acknowledged.</summary>
    Task MarkReadAsync(string profileId, long notificationId, CancellationToken cancellationToken = default);

    /// <summary>Works on any message and keeps an acknowledge time.</summary>
    Task MarkUnreadAsync(string profileId, long notificationId, CancellationToken cancellationToken = default);

    /// <summary>Acknowledges a message, which also marks it read. It never changes a game's lost-completion marker.</summary>
    Task AcknowledgeAsync(string profileId, long notificationId, CancellationToken cancellationToken = default);
}
