namespace ReAchieve.Core.Steam;

/// <summary>
/// One achievement definition from GetSchemaForGame. <see cref="Hidden"/> is kept as Steam reports it. For hidden
/// achievements <see cref="Description"/> is whatever the API returns, which may be null (SPEC R1, verified in #10):
/// the caller shows "Hidden" when there is no text. Icon URLs are null when Steam returns none.
/// </summary>
public sealed record AchievementDefinition(
    string ApiName,
    string DisplayName,
    string? Description,
    string? IconUrl,
    string? IconGrayUrl,
    bool Hidden);

/// <summary>The schema of one game: its achievement definitions (a non-empty list).</summary>
public sealed record GameSchema(IReadOnlyList<AchievementDefinition> Achievements);

/// <summary>Global unlock percentage of one achievement, 0 to 100.</summary>
public sealed record GlobalAchievementPercentage(string ApiName, double Percent);
