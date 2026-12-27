namespace ReAchieve.Web.Presentation;

/// <summary>
/// Achievement wording for the achievement row (SPEC 5.7, D15). Hidden achievements show "Hidden" until unlocked:
/// their name and text are not revealed while they are locked.
/// </summary>
public static class AchievementText
{
    public const string HiddenTitle = "Hidden achievement";

    public const string HiddenDescription = "Hidden until unlocked";

    public const string NoDescription = "No description";

    /// <summary>The name to show: the display name, the API name when there is none, or "Hidden achievement".</summary>
    public static string Title(bool hidden, bool unlocked, string? displayName, string apiName)
    {
        if (hidden && !unlocked)
        {
            return HiddenTitle;
        }

        return string.IsNullOrWhiteSpace(displayName) ? apiName : displayName;
    }

    /// <summary>"12.3% of players", or null when the global percentage is unknown.</summary>
    public static string? GlobalPercentText(double? percent) =>
        percent is null
            ? null
            : $"{percent.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}% of players";

    /// <summary>The text to show under the name.</summary>
    public static string Description(bool hidden, bool unlocked, string? description)
    {
        if (hidden && !unlocked)
        {
            return HiddenDescription;
        }

        return string.IsNullOrWhiteSpace(description) ? NoDescription : description;
    }
}
