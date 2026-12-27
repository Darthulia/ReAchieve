using ReAchieve.Core.Domain;

namespace ReAchieve.Core.Notifications;

/// <summary>How a stored message body is shown (SPEC 5.6). The stored text is never changed.</summary>
public static class NotificationText
{
    /// <summary>The most achievements a shown message names.</summary>
    public const int MaxShownAchievements = 5;

    // The prefix NotificationFactory gives each achievement line.
    private const string AchievementPrefix = "- ";

    /// <summary>
    /// The text to show: a message that lists achievements keeps the first <see cref="MaxShownAchievements"/> of
    /// them and counts the rest. Lines stay separated by <c>\n</c>.
    /// </summary>
    public static string ForDisplay(NotificationType type, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (type is not (NotificationType.NewAchievements
            or NotificationType.AchievementsRemoved
            or NotificationType.NoAchievementGameGainedAchievements))
        {
            return text;
        }

        var shown = new List<string>();
        var achievements = 0;
        var moreAt = 0;
        foreach (var line in text.Split('\n'))
        {
            if (!line.StartsWith(AchievementPrefix, StringComparison.Ordinal))
            {
                shown.Add(line);
            }
            else if (++achievements <= MaxShownAchievements)
            {
                shown.Add(line);
                moreAt = shown.Count;
            }
        }

        if (achievements > MaxShownAchievements)
        {
            shown.Insert(moreAt, FormattableString.Invariant($"and {achievements - MaxShownAchievements} more"));
        }

        return string.Join('\n', shown);
    }
}
