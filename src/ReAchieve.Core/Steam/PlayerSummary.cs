namespace ReAchieve.Core.Steam;

/// <summary>Profile name and avatar from GetPlayerSummaries (SPEC 5.1). <see cref="AvatarUrl"/> is null when Steam returns none.</summary>
public sealed record PlayerSummary(string DisplayName, string? AvatarUrl);
