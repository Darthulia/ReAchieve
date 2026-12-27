using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Notifications;
using ReAchieve.Core.Stores;

namespace ReAchieve.Infrastructure.Persistence;

/// <summary>
/// <see cref="INotificationStore"/> on the database. Every call opens a data scope for the named profile, so an id
/// of another profile's message matches nothing. Nothing here logs a title or text (SPEC 5.9).
/// </summary>
public sealed class NotificationStore(IAppDbContextFactory factory, TimeProvider time) : INotificationStore
{
    /// <exception cref="ArgumentException">The message breaks the acknowledge rule (SPEC 5.6).</exception>
    public async Task AddAsync(string profileId, Notification notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (NotificationFactory.RequiresAcknowledge(notification.Type) && !notification.ManualAcknowledge)
        {
            throw new ArgumentException("A message of this type must require acknowledging.", nameof(notification));
        }

        if (notification is { ManualAcknowledge: true, IsRead: true, AcknowledgedAt: null })
        {
            throw new ArgumentException("A message cannot be read before it is acknowledged.", nameof(notification));
        }

        await using var context = factory.CreateForProfile(profileId);
        context.Notifications.Add(notification);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Notification>> ListAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        return await context.Notifications
            .AsNoTracking()
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<int> CountUnreadAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        return await context.Notifications.CountAsync(n => !n.IsRead, cancellationToken);
    }

    public async Task MarkReadAsync(string profileId, long notificationId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);

        // One statement, so an unacknowledged manual message can never be marked read in between.
        await context.Notifications
            .Where(n => n.Id == notificationId && (!n.ManualAcknowledge || n.AcknowledgedAt != null))
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true), cancellationToken);
    }

    public async Task MarkUnreadAsync(string profileId, long notificationId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        await context.Notifications
            .Where(n => n.Id == notificationId)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, false), cancellationToken);
    }

    public async Task AcknowledgeAsync(string profileId, long notificationId, CancellationToken cancellationToken = default)
    {
        DateTime? now = time.GetUtcNow().UtcDateTime;
        await using var context = factory.CreateForProfile(profileId);

        // The first acknowledge time is kept.
        await context.Notifications
            .Where(n => n.Id == notificationId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(n => n.IsRead, true).SetProperty(n => n.AcknowledgedAt, n => n.AcknowledgedAt ?? now),
                cancellationToken);
    }
}
