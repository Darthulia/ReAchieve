using ReAchieve.Core.Domain;

namespace ReAchieve.Web.Presentation;

/// <summary>English labels for the notification types (SPEC 5.6). The UI is English only (SPEC 3).</summary>
public static class NotificationLabels
{
    public static string For(NotificationType type) => type switch
    {
        NotificationType.LostCompletion => "Lost completion",
        NotificationType.CompletionRegained => "Completion regained",
        NotificationType.NewAchievements => "New achievements",
        NotificationType.AchievementsRemoved => "Achievements removed",
        NotificationType.NoAchievementGameGainedAchievements => "Game gained achievements",
        NotificationType.RefreshFinished => "Refresh finished",
        NotificationType.RefreshFailed => "Refresh failed",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown notification type."),
    };
}
