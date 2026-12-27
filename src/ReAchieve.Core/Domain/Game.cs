namespace ReAchieve.Core.Domain;

/// <summary>Current state of one owned game for one profile (SPEC 5.5). Unique per (ProfileId, AppId).</summary>
public class Game : IProfileOwned
{
    public long Id { get; set; }

    public string ProfileId { get; set; } = string.Empty;

    public int AppId { get; set; }

    public string Name { get; set; } = string.Empty;

    public int PlaytimeMinutes { get; set; }

    /// <summary>
    /// The total playtime Steam listed when this game was last fetched successfully by a bulk refresh; null when not
    /// known. A soft refresh fetches an incomplete game only when the listed playtime differs from this (SPEC 5.3).
    /// </summary>
    public int? PlaytimeAtFetchMinutes { get; set; }

    /// <summary>Playtime in the last two weeks as of <see cref="RecentPlaytimeReadAt"/>; 0 when Steam sent none.</summary>
    public int RecentPlaytimeMinutes { get; set; }

    /// <summary>When a two-week playtime above zero was read (UTC), otherwise null.</summary>
    public DateTime? RecentPlaytimeReadAt { get; set; }

    /// <summary>Last played (UTC), null when Steam reports never.</summary>
    public DateTime? LastPlayedAt { get; set; }

    /// <summary>True when the game has achievements, false when it has none (SPEC 5.2), null when not checked yet.</summary>
    public bool? HasAchievements { get; set; }

    public int TotalAchievements { get; set; }

    public int UnlockedAchievements { get; set; }

    /// <summary>
    /// Set when lost completion is detected or marked by hand, cleared when 100% is regained (SPEC 5.5).
    /// </summary>
    public DateTime? LostCompletionSince { get; set; }

    /// <summary>
    /// True when <see cref="LostCompletionSince"/> was set by hand, not detected (SPEC 5.5). Only such a mark can be
    /// removed by hand.
    /// </summary>
    public bool LostCompletionByHand { get; set; }

    /// <summary>
    /// On the owner's ignore list: the game is left out of "Next to get" and nothing else (SPEC 5.7 page 5).
    /// </summary>
    public bool IgnoredInNextToGet { get; set; }

    /// <summary>When this game was last fetched successfully (UTC).</summary>
    public DateTime? LastCheckedAt { get; set; }

    /// <summary>The achievement count when the schema was cached; null when it must be fetched (SPEC 5.2).</summary>
    public int? SchemaAchievementCount { get; set; }

    /// <summary>When the global percentages were last fetched (UTC).</summary>
    public DateTime? GlobalPercentsFetchedAt { get; set; }

    public List<GameAchievement> Achievements { get; set; } = [];

    public List<GameSnapshot> Snapshots { get; set; } = [];
}
