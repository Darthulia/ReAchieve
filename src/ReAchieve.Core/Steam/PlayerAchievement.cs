namespace ReAchieve.Core.Steam;

/// <summary>
/// One achievement of one game for one profile, as returned by GetPlayerAchievements.
/// <see cref="UnlockTimeUtc"/> is null when the achievement is locked or Steam reports no unlock time (0).
/// <see cref="Name"/> and <see cref="Description"/> are null when Steam does not return them (hidden achievements, or no language).
/// </summary>
public sealed record PlayerAchievement(
    string ApiName,
    bool Unlocked,
    DateTimeOffset? UnlockTimeUtc,
    string? Name,
    string? Description);
