namespace ReAchieve.Core.Domain;

/// <summary>Notification types (SPEC 5.6). Stored by name, so the order can change safely.</summary>
public enum NotificationType
{
    LostCompletion,
    CompletionRegained,
    NewAchievements,
    AchievementsRemoved,
    NoAchievementGameGainedAchievements,
    RefreshFinished,
    RefreshFailed,
}
