using ReAchieve.Core.Domain;
using ReAchieve.Core.Stores;

namespace ReAchieve.Core.Notifications;

/// <summary>
/// Creates and stores a message from any part of the app (SPEC 5.6), stamped with the current time. Messages that
/// belong to a detection result are not created here: they are built with
/// <see cref="NotificationFactory.FromEvents"/> and saved in the same transaction as the game state.
/// </summary>
public sealed class NotificationService(INotificationStore store, TimeProvider time)
{
    public Task CreateAsync(
        string profileId,
        NotificationType type,
        string title,
        string text,
        int? appId = null,
        CancellationToken cancellationToken = default) =>
        store.AddAsync(
            profileId,
            NotificationFactory.Create(type, title, text, time.GetUtcNow().UtcDateTime, appId),
            cancellationToken);
}
