using System.Globalization;
using System.Text;
using ReAchieve.Core.Completion;
using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;

namespace ReAchieve.Core.Notifications;

/// <summary>
/// Builds new messages (SPEC 5.6). Pure: no I/O and no clock, so a caller can save the result in its own unit of
/// work, for example in the same transaction as the game state the events came from. A built message has an empty
/// <c>ProfileId</c>: the data context that saves it stamps its own profile.
/// <para>
/// Text made from a detection event is deterministic (invariant culture, achievements ordered by API name, lines
/// joined by <c>\n</c>) and states only what Steam's API shows: a renamed achievement is reported as one new and one
/// removed, never as a rename (SPEC 9, R4). The title and text must never be logged.
/// </para>
/// </summary>
public static class NotificationFactory
{
    /// <summary>The longest title; a longer one is shortened.</summary>
    public const int MaxTitleLength = 256;

    /// <summary>True for the types that stay unread until acknowledged (SPEC 5.6).</summary>
    public static bool RequiresAcknowledge(NotificationType type) =>
        type is NotificationType.LostCompletion or NotificationType.NoAchievementGameGainedAchievements;

    /// <summary>A new unread message of any type.</summary>
    /// <exception cref="ArgumentException"><paramref name="createdAtUtc"/> is not of kind UTC.</exception>
    public static Notification Create(
        NotificationType type, string title, string text, DateTime createdAtUtc, int? appId = null)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(text);
        if (createdAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("The message time must be UTC.", nameof(createdAtUtc));
        }

        return new Notification
        {
            Type = type,
            Title = Shorten(title),
            Text = text,
            CreatedAt = createdAtUtc,
            AppId = appId,
            ManualAcknowledge = RequiresAcknowledge(type),
        };
    }

    /// <summary>One message per event, in the order of the events.</summary>
    /// <exception cref="ArgumentException"><paramref name="createdAtUtc"/> is not of kind UTC.</exception>
    public static IReadOnlyList<Notification> FromEvents(IEnumerable<DetectionEvent> events, DateTime createdAtUtc)
    {
        ArgumentNullException.ThrowIfNull(events);
        return [.. events.Select(e => FromEvent(e, createdAtUtc))];
    }

    /// <summary>The message for one detection event, linked to its game.</summary>
    /// <exception cref="ArgumentException"><paramref name="createdAtUtc"/> is not of kind UTC.</exception>
    public static Notification FromEvent(DetectionEvent detected, DateTime createdAtUtc)
    {
        ArgumentNullException.ThrowIfNull(detected);
        var game = OneLine(detected.GameName);
        var (type, heading, lines) = detected switch
        {
            DetectionEvent.LostCompletion => (
                NotificationType.LostCompletion,
                "Lost 100% completion",
                [$"{game} was at 100% completion before and is not now."]),
            DetectionEvent.CompletionRegained => (
                NotificationType.CompletionRegained,
                "Completion regained",
                [$"{game} is at 100% completion again."]),
            DetectionEvent.NewAchievements e => (
                NotificationType.NewAchievements,
                "New achievements",
                Listed($"Steam lists {Count(e.Achievements.Count)} for {game} that it did not list before:", e.Achievements)),
            DetectionEvent.AchievementsRemoved e => (
                NotificationType.AchievementsRemoved,
                "Achievements removed",
                Listed($"Steam no longer lists {Count(e.Achievements.Count)} for {game}:", e.Achievements)),
            DetectionEvent.NoAchievementGameGainedAchievements e => (
                NotificationType.NoAchievementGameGainedAchievements,
                "Achievements added",
                Listed($"{game} had no achievements before. Steam now lists {Count(e.Achievements.Count)}:", e.Achievements)),
            _ => throw new ArgumentOutOfRangeException(nameof(detected), "Unknown detection event."),
        };

        var text = string.Join('\n', (IEnumerable<string>)[.. lines, Progress(detected.Unlocked, detected.Total)]);
        return Create(type, $"{heading}: {game}", text, createdAtUtc, detected.AppId);
    }

    private static List<string> Listed(string intro, IReadOnlyList<EventAchievement> achievements) =>
        [intro, .. achievements.OrderBy(a => a.ApiName, StringComparer.Ordinal).Select(Line)];

    private static string Line(EventAchievement achievement)
    {
        var name = OneLine(achievement.DisplayName);
        var line = new StringBuilder("- ").Append(name.Length > 0 ? name : achievement.ApiName);

        var description = OneLine(achievement.Description);
        if (description.Length > 0)
        {
            line.Append(": ").Append(description);
        }

        if (achievement.GlobalPercent is { } percent)
        {
            line.Append(CultureInfo.InvariantCulture, $" ({percent:0.##}% of players)");
        }

        return line.ToString();
    }

    private static string OneLine(string? value) =>
        string.Join(' ', (value ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();

    private static string Count(int count) =>
        FormattableString.Invariant($"{count} {(count == 1 ? "achievement" : "achievements")}");

    private static string Progress(int unlocked, int total)
    {
        var percent = CompletionRule.Percent(unlocked, total);
        var suffix = percent is null ? string.Empty : FormattableString.Invariant($" ({percent}%)");
        return FormattableString.Invariant($"Unlocked {unlocked} of {Count(total)}{suffix}.");
    }

    private static string Shorten(string title)
    {
        if (title.Length <= MaxTitleLength)
        {
            return title;
        }

        // Do not cut a surrogate pair in half.
        var length = MaxTitleLength - 3;
        if (char.IsHighSurrogate(title[length - 1]))
        {
            length--;
        }

        return string.Concat(title.AsSpan(0, length), "...");
    }
}
