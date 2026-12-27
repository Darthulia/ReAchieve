using System.Globalization;
using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Notifications;
using Xunit;

namespace ReAchieve.Tests.Notifications;

public sealed class NotificationFactoryTests
{
    private static readonly DateTime Now = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    [Theory]
    [InlineData(NotificationType.LostCompletion, true)]
    [InlineData(NotificationType.NoAchievementGameGainedAchievements, true)]
    [InlineData(NotificationType.CompletionRegained, false)]
    [InlineData(NotificationType.NewAchievements, false)]
    [InlineData(NotificationType.AchievementsRemoved, false)]
    [InlineData(NotificationType.RefreshFinished, false)]
    [InlineData(NotificationType.RefreshFailed, false)]
    public void OnlyLostCompletionAndGainedNeedAcknowledging(NotificationType type, bool manual)
    {
        var notification = NotificationFactory.Create(type, "title", "text", Now, appId: 10);

        Assert.Equal(type, notification.Type);
        Assert.Equal("title", notification.Title);
        Assert.Equal("text", notification.Text);
        Assert.Equal(Now, notification.CreatedAt);
        Assert.Equal(10, notification.AppId);
        Assert.Equal(manual, notification.ManualAcknowledge);
        Assert.False(notification.IsRead);
        Assert.Null(notification.AcknowledgedAt);
        Assert.Empty(notification.ProfileId);
    }

    [Fact]
    public void ALocalOrUnspecifiedTimeIsRefused()
    {
        var local = DateTime.SpecifyKind(Now, DateTimeKind.Unspecified);

        Assert.Throws<ArgumentException>(() => NotificationFactory.Create(NotificationType.RefreshFinished, "t", "x", local));
    }

    [Fact]
    public void LostCompletionStatesTheCountsAndNoCause()
    {
        var notification = NotificationFactory.FromEvent(new DetectionEvent.LostCompletion(10, "Fake Game", 3, 2), Now);

        Assert.Equal(NotificationType.LostCompletion, notification.Type);
        Assert.Equal("Lost 100% completion: Fake Game", notification.Title);
        Assert.Equal("Fake Game was at 100% completion before and is not now.\nUnlocked 2 of 3 achievements (66.6%).", notification.Text);
        Assert.Equal(10, notification.AppId);
        Assert.True(notification.ManualAcknowledge);
    }

    [Fact]
    public void CompletionRegained()
    {
        var notification = NotificationFactory.FromEvent(new DetectionEvent.CompletionRegained(10, "Fake Game", 1, 1), Now);

        Assert.Equal(NotificationType.CompletionRegained, notification.Type);
        Assert.Equal("Completion regained: Fake Game", notification.Title);
        Assert.Equal("Fake Game is at 100% completion again.\nUnlocked 1 of 1 achievement (100.0%).", notification.Text);
        Assert.False(notification.ManualAcknowledge);
    }

    [Fact]
    public void NewAchievementsAreListedByApiNameOrderWithWhatIsKnown()
    {
        EventAchievement[] added =
        [
            new("b_two", "Second", "Do it\r\ntwice", 4.25),
            new("a_one"),
        ];

        var notification = NotificationFactory.FromEvent(new DetectionEvent.NewAchievements(10, "Fake Game", 4, 2, added), Now);

        Assert.Equal(NotificationType.NewAchievements, notification.Type);
        Assert.Equal("New achievements: Fake Game", notification.Title);
        Assert.Equal(
            "Steam lists 2 achievements for Fake Game that it did not list before:\n"
            + "- a_one\n"
            + "- Second: Do it twice (4.25% of players)\n"
            + "Unlocked 2 of 4 achievements (50.0%).",
            notification.Text);
    }

    [Fact]
    public void RemovedAchievements()
    {
        var notification = NotificationFactory.FromEvent(
            new DetectionEvent.AchievementsRemoved(10, "Fake Game", 2, 2, [new("old", "Old one")]), Now);

        Assert.Equal(NotificationType.AchievementsRemoved, notification.Type);
        Assert.Equal("Achievements removed: Fake Game", notification.Title);
        Assert.Equal(
            "Steam no longer lists 1 achievement for Fake Game:\n- Old one\nUnlocked 2 of 2 achievements (100.0%).",
            notification.Text);
    }

    [Fact]
    public void AGameThatGainedAchievements()
    {
        var notification = NotificationFactory.FromEvent(
            new DetectionEvent.NoAchievementGameGainedAchievements(10, "Fake Game", 1, 0, [new("first", "First")]), Now);

        Assert.Equal(NotificationType.NoAchievementGameGainedAchievements, notification.Type);
        Assert.Equal("Achievements added: Fake Game", notification.Title);
        Assert.Equal(
            "Fake Game had no achievements before. Steam now lists 1 achievement:\n- First\nUnlocked 0 of 1 achievement (0.0%).",
            notification.Text);
        Assert.True(notification.ManualAcknowledge);
    }

    [Fact]
    public void ARenameIsStatedAsRemovedAndNewNeverAsARename()
    {
        DetectionEvent[] events =
        [
            new DetectionEvent.NewAchievements(10, "Fake Game", 1, 0, [new("new_name", "Winner")]),
            new DetectionEvent.AchievementsRemoved(10, "Fake Game", 1, 0, [new("old_name", "Winner")]),
        ];

        var texts = NotificationFactory.FromEvents(events, Now).Select(n => n.Title + "\n" + n.Text).ToList();

        Assert.Equal(2, texts.Count);
        Assert.Contains("did not list before:\n- Winner\n", texts[0], StringComparison.Ordinal);
        Assert.Contains("no longer lists 1 achievement for Fake Game:\n- Winner\n", texts[1], StringComparison.Ordinal);
        Assert.All(texts, t => Assert.DoesNotContain("renam", t, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TextDoesNotDependOnTheCurrentCultureOrTheListOrder()
    {
        EventAchievement[] added = [new("a", "A", null, 0.5), new("b", "B")];
        var expected = NotificationFactory.FromEvent(new DetectionEvent.NewAchievements(10, "Fake Game", 3, 1, added), Now).Text;

        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("sv-SE");
            var text = NotificationFactory.FromEvent(
                new DetectionEvent.NewAchievements(10, "Fake Game", 3, 1, [added[1], added[0]]), Now).Text;

            Assert.Equal(expected, text);
            Assert.Contains("(0.5% of players)", text, StringComparison.Ordinal);
            Assert.Contains("(33.3%)", text, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void ALongGameNameIsShortenedInTheTitleOnly()
    {
        var name = new string('x', 500);

        var notification = NotificationFactory.FromEvent(new DetectionEvent.LostCompletion(10, name, 2, 1), Now);

        Assert.Equal(NotificationFactory.MaxTitleLength, notification.Title.Length);
        Assert.EndsWith("...", notification.Title, StringComparison.Ordinal);
        Assert.StartsWith(name, notification.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void ShorteningATitleNeverCutsASurrogatePairInHalf()
    {
        // The pair starts at the last kept position, so both halves must go.
        var kept = new string('x', NotificationFactory.MaxTitleLength - 4);

        var notification = NotificationFactory.Create(NotificationType.RefreshFinished, kept + "\U0001F600yyyy", "text", Now);

        Assert.Equal(kept + "...", notification.Title);
    }

    [Fact]
    public void ALineBreakInAGameNameDoesNotBreakTheTitleOrTheText()
    {
        var notification = NotificationFactory.FromEvent(new DetectionEvent.LostCompletion(10, "Fake\r\nGame", 2, 1), Now);

        Assert.Equal("Lost 100% completion: Fake Game", notification.Title);
        Assert.StartsWith("Fake Game was at 100%", notification.Text, StringComparison.Ordinal);
    }
}
