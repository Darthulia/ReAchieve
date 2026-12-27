using ReAchieve.Core.Domain;
using ReAchieve.Core.Notifications;
using Xunit;

namespace ReAchieve.Tests.Notifications;

public sealed class NotificationTextTests
{
    private static string Message(int achievements) => string.Join(
        '\n',
        [
            "Intro:",
            .. Enumerable.Range(1, achievements).Select(i => $"- Achievement {i}"),
            "Unlocked 1 of 80 achievements (1%).",
        ]);

    [Theory]
    [InlineData(NotificationType.NewAchievements)]
    [InlineData(NotificationType.AchievementsRemoved)]
    [InlineData(NotificationType.NoAchievementGameGainedAchievements)]
    public void A_long_achievement_list_shows_five_and_counts_the_rest(NotificationType type)
    {
        var shown = NotificationText.ForDisplay(type, Message(77));

        Assert.Equal(
            "Intro:\n- Achievement 1\n- Achievement 2\n- Achievement 3\n- Achievement 4\n- Achievement 5\n"
            + "and 72 more\nUnlocked 1 of 80 achievements (1%).",
            shown);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void Five_achievements_or_fewer_are_all_shown(int achievements)
    {
        var text = Message(achievements);

        Assert.Equal(text, NotificationText.ForDisplay(NotificationType.NewAchievements, text));
    }

    [Fact]
    public void Other_types_are_shown_as_stored()
    {
        var text = Message(8);

        Assert.Equal(text, NotificationText.ForDisplay(NotificationType.RefreshFinished, text));
    }
}
