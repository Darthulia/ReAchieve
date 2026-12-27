using ReAchieve.Core.Domain;
using ReAchieve.Web.Presentation;
using Xunit;

namespace ReAchieve.Tests.Web;

/// <summary>Pure display helpers used by the shared components (issues #28, #29).</summary>
public class PresentationTests
{
    // ---- Navigation badge text ----

    [Theory]
    [InlineData(0, "")]
    [InlineData(-3, "")]
    [InlineData(1, "1")]
    [InlineData(99, "99")]
    [InlineData(100, "99+")]
    public void NavBadge_Text(int count, string expected) =>
        Assert.Equal(expected, NavBadge.Text(count));

    // ---- Achievement icons (#148) ----

    [Theory]
    [InlineData(
        "https://steamcdn-a.akamaihd.net/steamcommunity/public/images/apps/10/abc.jpg",
        "https://shared.akamai.steamstatic.com/community_assets/images/apps/10/abc.jpg")]
    [InlineData("https://example.invalid/icon.jpg", "https://example.invalid/icon.jpg")]
    [InlineData(null, null)]
    public void IconUrl_MovesOldAddressesToTheHostThatHasThem(string? stored, string? shown) =>
        Assert.Equal(shown, GameImage.IconUrl(stored));

    // ---- Local time (SPEC 5.2: stored UTC, shown in local time) ----

    [Fact]
    public void LocalTime_ShowsUtcInstantInTheGivenZone()
    {
        var plusTwo = TimeZoneInfo.CreateCustomTimeZone("Test +2", TimeSpan.FromHours(2), "Test +2", "Test +2");
        var utc = new DateTime(2026, 6, 1, 22, 30, 0, DateTimeKind.Utc);

        Assert.Equal("2026-06-02 00:30", LocalTime.Show(utc, plusTwo));
    }

    [Fact]
    public void LocalTime_TreatsUnspecifiedKindAsUtc()
    {
        var plusTwo = TimeZoneInfo.CreateCustomTimeZone("Test +2", TimeSpan.FromHours(2), "Test +2", "Test +2");
        var unspecified = new DateTime(2026, 1, 10, 9, 0, 0, DateTimeKind.Unspecified);

        Assert.Equal("2026-01-10 11:00", LocalTime.Show(unspecified, plusTwo));
    }

    [Fact]
    public void LocalTime_NullableWithoutValue_IsNull()
    {
        Assert.Null(LocalTime.ShowOrNull(null));
    }

    [Fact]
    public void LocalTime_UsesTheMachineZoneByDefault()
    {
        var utc = new DateTime(2026, 3, 3, 12, 0, 0, DateTimeKind.Utc);
        var expected = TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local).ToString("yyyy-MM-dd HH:mm",
            System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(expected, LocalTime.Show(utc));
    }

    // ---- Achievement text: hidden achievements stay hidden until unlocked (SPEC D15) ----

    [Fact]
    public void AchievementTitle_HiddenAndLocked_HidesTheName()
    {
        Assert.Equal("Hidden achievement", AchievementText.Title(hidden: true, unlocked: false, "Secret", "SECRET_1"));
    }

    [Fact]
    public void AchievementTitle_HiddenAndUnlocked_ShowsTheName()
    {
        Assert.Equal("Secret", AchievementText.Title(hidden: true, unlocked: true, "Secret", "SECRET_1"));
    }

    [Fact]
    public void AchievementTitle_WithoutDisplayName_FallsBackToTheApiName()
    {
        Assert.Equal("ACH_ONE", AchievementText.Title(hidden: false, unlocked: false, null, "ACH_ONE"));
        Assert.Equal("ACH_TWO", AchievementText.Title(hidden: false, unlocked: false, "  ", "ACH_TWO"));
    }

    [Fact]
    public void AchievementDescription_HiddenAndLocked_SaysHiddenUntilUnlocked()
    {
        Assert.Equal(
            "Hidden until unlocked",
            AchievementText.Description(hidden: true, unlocked: false, "Some text the API may send"));
    }

    [Fact]
    public void AchievementDescription_HiddenAndUnlocked_ShowsTheText()
    {
        Assert.Equal("Some text", AchievementText.Description(hidden: true, unlocked: true, "Some text"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AchievementDescription_Missing_SaysNoDescription(string? description)
    {
        Assert.Equal("No description", AchievementText.Description(hidden: false, unlocked: false, description));
    }

    [Fact]
    public void AchievementGlobalPercent_ShowsOneDecimal_OrNothingWhenUnknown()
    {
        Assert.Equal("12.3% of players", AchievementText.GlobalPercentText(12.34));
        Assert.Equal("100.0% of players", AchievementText.GlobalPercentText(100));
        Assert.Null(AchievementText.GlobalPercentText(null));
    }

    // ---- Progress: completion rule from Core, shared label ----

    [Fact]
    public void Progress_Value_IsTheRoundedDownPercentage()
    {
        Assert.Equal(33.3, ProgressFormat.Value(1, 3));
        Assert.Equal(100.0, ProgressFormat.Value(3, 3));
        Assert.Equal(0.0, ProgressFormat.Value(0, 3));
    }

    [Fact]
    public void Progress_Value_WithoutAchievements_IsZero()
    {
        Assert.Equal(0.0, ProgressFormat.Value(0, 0));
    }

    [Fact]
    public void Progress_Label_ShowsCountsAndPercentage()
    {
        Assert.Equal("1 of 3 (33.3%)", ProgressFormat.Label(1, 3));
        Assert.Equal("3 of 3 (100.0%)", ProgressFormat.Label(3, 3));
    }

    [Fact]
    public void Progress_Label_NeverRoundsUpToOneHundred()
    {
        Assert.Equal("1999 of 2000 (99.9%)", ProgressFormat.Label(1999, 2000));
    }

    [Fact]
    public void Progress_Label_WithoutAchievements_SaysSo()
    {
        Assert.Equal("No achievements", ProgressFormat.Label(0, 0));
    }

    // ---- Notification labels: every type has one ----

    [Fact]
    public void NotificationLabels_EveryTypeHasADistinctNonEmptyLabel()
    {
        var labels = Enum.GetValues<NotificationType>().Select(NotificationLabels.For).ToList();

        Assert.All(labels, label => Assert.False(string.IsNullOrWhiteSpace(label)));
        Assert.Equal(labels.Count, labels.Distinct().Count());
    }

    // ---- Game images: Steam CDN URL built from the app id only ----

    [Fact]
    public void GameImage_HeaderUrl_IsBuiltFromTheAppIdOnly()
    {
        Assert.Equal(
            "https://cdn.akamai.steamstatic.com/steam/apps/440/header.jpg",
            GameImage.HeaderUrl(440));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void GameImage_HeaderUrl_RejectsNonPositiveIds(int appId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GameImage.HeaderUrl(appId));
    }
}

public class PlaytimeFormatTests
{
    [Theory]
    [InlineData(0, "none recorded")]
    [InlineData(45, "45 min")]
    [InlineData(60, "1.0 h")]
    [InlineData(119, "1.9 h")]
    [InlineData(74100, "1235.0 h")]
    public void ShowsMinutesBelowAnHourThenHoursRoundedDown(int minutes, string expected) =>
        Assert.Equal(expected, PlaytimeFormat.Label(minutes));
}
