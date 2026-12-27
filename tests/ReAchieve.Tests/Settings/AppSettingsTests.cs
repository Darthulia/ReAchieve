using ReAchieve.Core.Settings;
using Xunit;

namespace ReAchieve.Tests.Settings;

public sealed class AppSettingsTests
{
    [Fact]
    public void TheDefaultsAreThoseOfTheSpecAndAreValid()
    {
        var settings = new AppSettings();

        Assert.Equal(4, settings.Concurrency);
        Assert.Equal(250, settings.BatchDelayMilliseconds);
        Assert.Equal(3, settings.MaxAttempts);
        Assert.Equal(1000, settings.BackoffBaseMilliseconds);
        Assert.Equal(50, settings.SanityThresholdPercent);
        Assert.Equal(
            [("Legendary", 1), ("Epic", 5), ("Rare", 20)],
            RarityTiers.Parse(settings.RarityTiers)!.Select(t => (t.Name, (int)t.Under)));
        Assert.Equal((75, 5), (settings.PageWidthPercent, settings.GamesPerRow));
        Assert.Equal(new TimeOnly(0, 0), settings.DailyEarliestTime);
        Assert.True(settings.DailyRefreshEnabled);
        Assert.Equal(5, settings.NotificationPopoverCount);
        Assert.Equal((CompletedMarkStyle.Sash, "#e0ac2b", 100), (settings.CompletedMark, settings.CompletedGlowColor, settings.CompletedRibbonSizePercent));
        Assert.Empty(AppSettingsValidator.Validate(settings));
    }

    [Theory]
    [InlineData(nameof(AppSettings.Concurrency), 0)]
    [InlineData(nameof(AppSettings.Concurrency), 17)]
    [InlineData(nameof(AppSettings.BatchDelayMilliseconds), -1)]
    [InlineData(nameof(AppSettings.BatchDelayMilliseconds), 10_001)]
    [InlineData(nameof(AppSettings.MaxAttempts), 0)]
    [InlineData(nameof(AppSettings.MaxAttempts), 11)]
    [InlineData(nameof(AppSettings.BackoffBaseMilliseconds), -1)]
    [InlineData(nameof(AppSettings.BackoffBaseMilliseconds), 60_001)]
    [InlineData(nameof(AppSettings.SanityThresholdPercent), -1)]
    [InlineData(nameof(AppSettings.SanityThresholdPercent), 101)]
    [InlineData(nameof(AppSettings.NotificationPopoverCount), 0)]
    [InlineData(nameof(AppSettings.NotificationPopoverCount), 21)]
    [InlineData(nameof(AppSettings.PageWidthPercent), 49)]
    [InlineData(nameof(AppSettings.PageWidthPercent), 101)]
    [InlineData(nameof(AppSettings.GamesPerRow), 2)]
    [InlineData(nameof(AppSettings.GamesPerRow), 9)]
    [InlineData(nameof(AppSettings.CompletedRibbonSizePercent), 49)]
    [InlineData(nameof(AppSettings.CompletedRibbonSizePercent), 201)]
    public void AValueOutsideItsRangeIsRejectedWithAMessageNamingIt(string name, double value)
    {
        var settings = new AppSettings();
        var property = typeof(AppSettings).GetProperty(name)!;
        property.SetValue(settings, Convert.ChangeType(value, property.PropertyType, System.Globalization.CultureInfo.InvariantCulture));

        var error = Assert.Single(AppSettingsValidator.Validate(settings));

        Assert.Contains(name, error.MemberNames);
        Assert.Contains(name, error.ErrorMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("A", 0, "#000000", "above 0")]
    [InlineData("A", 100.1, "#000000", "at most 100")]
    [InlineData(" ", 5, "#000000", "name")]
    [InlineData("A", 5, "red; x: y", "#rrggbb")]
    [InlineData("A", 20, "#000000", "same percentage")]
    public void AnUnusableRarityTierIsRejected(string name, double under, string color, string message)
    {
        var settings = new AppSettings
        {
            RarityTiers = RarityTiers.Format([new(name, under, color), new("B", 20, "#ffffff")]),
        };

        var error = Assert.Single(AppSettingsValidator.Validate(settings));

        Assert.Contains(message, error.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains(nameof(AppSettings.RarityTiers), error.MemberNames);
    }

    [Fact]
    public void RarityTextThatCannotBeReadOrHoldsTooManyTiersIsRejected()
    {
        var many = RarityTiers.Format(Enumerable.Range(1, RarityTiers.Maximum + 1).Select(i => new RarityTier("T", i, "#000000")));

        Assert.Single(AppSettingsValidator.Validate(new AppSettings { RarityTiers = "nonsense" }));
        Assert.Single(AppSettingsValidator.Validate(new AppSettings { RarityTiers = many }));
    }

    [Fact]
    public void TheRangeLimitsThemselvesAreAccepted()
    {
        var settings = new AppSettings
        {
            Concurrency = 16,
            BatchDelayMilliseconds = 0,
            MaxAttempts = 1,
            BackoffBaseMilliseconds = 0,
            SanityThresholdPercent = 100,
            RarityTiers = RarityTiers.Format([new("Only", 100, "#000000")]),
            PageWidthPercent = 100,
            GamesPerRow = 8,
            NotificationPopoverCount = 20,
            CompletedRibbonSizePercent = 200,
        };

        Assert.Empty(AppSettingsValidator.Validate(settings));
    }
}
