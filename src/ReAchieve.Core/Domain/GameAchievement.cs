namespace ReAchieve.Core.Domain;

/// <summary>
/// Current state of one achievement of a game for one profile, with cached display data (SPEC 5.5).
/// Belongs to the game (ProfileId, AppId); unique per (ProfileId, AppId, ApiName).
/// </summary>
public class GameAchievement : IProfileOwned
{
    public long Id { get; set; }

    public string ProfileId { get; set; } = string.Empty;

    public int AppId { get; set; }

    public string ApiName { get; set; } = string.Empty;

    public bool Unlocked { get; set; }

    /// <summary>Unlock time (UTC), null when locked or unknown.</summary>
    public DateTime? UnlockedAt { get; set; }

    public string? DisplayName { get; set; }

    public string? Description { get; set; }

    public bool Hidden { get; set; }

    public string? IconUrl { get; set; }

    public string? IconGrayUrl { get; set; }

    /// <summary>Global unlock percentage when known (cached, SPEC 5.2).</summary>
    public double? GlobalPercent { get; set; }
}
