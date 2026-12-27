namespace ReAchieve.Core.Detection;

/// <summary>An achievement named by a detection event, with the display data known at detection time.</summary>
public sealed record EventAchievement(
    string ApiName,
    string? DisplayName = null,
    string? Description = null,
    double? GlobalPercent = null);

/// <summary>
/// Something detection found for one game (SPEC 5.5). <see cref="Total"/> and <see cref="Unlocked"/> are the counts
/// after the change. An event names no profile: it belongs to the profile whose game was compared.
/// </summary>
public abstract record DetectionEvent
{
    private DetectionEvent(int appId, string gameName, int total, int unlocked)
    {
        AppId = appId;
        GameName = gameName;
        Total = total;
        Unlocked = unlocked;
    }

    public int AppId { get; }

    public string GameName { get; }

    public int Total { get; }

    public int Unlocked { get; }

    /// <summary>The game was at 100% in an earlier snapshot and is now below.</summary>
    public sealed record LostCompletion(int AppId, string GameName, int Total, int Unlocked)
        : DetectionEvent(AppId, GameName, Total, Unlocked);

    /// <summary>A game that had lost completion is at 100% again.</summary>
    public sealed record CompletionRegained(int AppId, string GameName, int Total, int Unlocked)
        : DetectionEvent(AppId, GameName, Total, Unlocked);

    public sealed record NewAchievements(
        int AppId, string GameName, int Total, int Unlocked, IReadOnlyList<EventAchievement> Achievements)
        : DetectionEvent(AppId, GameName, Total, Unlocked);

    public sealed record AchievementsRemoved(
        int AppId, string GameName, int Total, int Unlocked, IReadOnlyList<EventAchievement> Achievements)
        : DetectionEvent(AppId, GameName, Total, Unlocked);

    /// <summary>A game stored as having no achievements now has some.</summary>
    public sealed record NoAchievementGameGainedAchievements(
        int AppId, string GameName, int Total, int Unlocked, IReadOnlyList<EventAchievement> Achievements)
        : DetectionEvent(AppId, GameName, Total, Unlocked);
}
