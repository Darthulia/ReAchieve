namespace ReAchieve.Core.Domain;

/// <summary>A stored message (SPEC 5.6). Messages are kept permanently.</summary>
public class Notification : IProfileOwned
{
    public long Id { get; set; }

    public string ProfileId { get; set; } = string.Empty;

    public NotificationType Type { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    /// <summary>When the message was created (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Optional link to a game of the same profile, by app id.</summary>
    public int? AppId { get; set; }

    public bool IsRead { get; set; }

    public bool ManualAcknowledge { get; set; }

    /// <summary>When the message was acknowledged (UTC), null when not acknowledged.</summary>
    public DateTime? AcknowledgedAt { get; set; }
}
