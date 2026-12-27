using System.ComponentModel.DataAnnotations;

namespace ReAchieve.Core.Settings;

/// <summary>
/// The settings the owner can change (SPEC 5.3, 5.4, 5.7). The values here are the built-in defaults; the
/// <c>Settings</c> section of <c>appsettings.json</c> overrides them, and values saved in the database override both.
/// No secret is ever a setting.
/// </summary>
public sealed record AppSettings
{
    public const string SectionName = "Settings";

    private const string RangeMessage = "{0} must be between {1} and {2}.";

    /// <summary>Most Steam requests in flight at once.</summary>
    [Range(1, 16, ErrorMessage = RangeMessage)]
    public int Concurrency { get; set; } = 4;

    /// <summary>Short delay between batches of requests.</summary>
    [Range(0, 10_000, ErrorMessage = RangeMessage)]
    public int BatchDelayMilliseconds { get; set; } = 250;

    /// <summary>Total attempts for a request, including the first.</summary>
    [Range(1, 10, ErrorMessage = RangeMessage)]
    public int MaxAttempts { get; set; } = 3;

    /// <summary>Wait before the second attempt; it doubles for each further one.</summary>
    [Range(0, 60_000, ErrorMessage = RangeMessage)]
    public int BackoffBaseMilliseconds { get; set; } = 1000;

    /// <summary>A hard refresh that finds less than this share of the known games is not saved.</summary>
    [Range(0, 100, ErrorMessage = RangeMessage)]
    public int SanityThresholdPercent { get; set; } = 50;

    /// <summary>The rarity tiers, as <see cref="Settings.RarityTiers"/> writes them.</summary>
    [ValidRarityTiers]
    public string RarityTiers { get; set; } = Settings.RarityTiers.Default;

    /// <summary>Local time of day before which the daily refresh is not due.</summary>
    public TimeOnly DailyEarliestTime { get; set; } = TimeOnly.MinValue;

    public bool DailyRefreshEnabled { get; set; } = true;

    /// <summary>How many of the newest messages the bell's popover lists (SPEC 5.6).</summary>
    [Range(1, 20, ErrorMessage = RangeMessage)]
    public int NotificationPopoverCount { get; set; } = 5;

    /// <summary>How much of the window the pages use (SPEC 5.8).</summary>
    [Range(50, 100, ErrorMessage = RangeMessage)]
    public int PageWidthPercent { get; set; } = 75;

    /// <summary>Most game cards in one row; a narrow window shows fewer (SPEC 5.8).</summary>
    [Range(3, 8, ErrorMessage = RangeMessage)]
    public int GamesPerRow { get; set; } = 5;

    /// <summary>The mark on a completed game's card.</summary>
    [EnumDataType(typeof(CompletedMarkStyle), ErrorMessage = "{0} is not a known style.")]
    public CompletedMarkStyle CompletedMark { get; set; } = CompletedMarkStyle.Sash;

    /// <summary>The glow around a completed game's card, as <c>#rrggbb</c>.</summary>
    [RegularExpression("^#[0-9a-fA-F]{6}$", ErrorMessage = "{0} must be a colour such as #e0ac2b.")]
    public string CompletedGlowColor { get; set; } = "#e0ac2b";

    /// <summary>The size of the hanging ribbon, in percent of its normal size.</summary>
    [Range(50, 200, ErrorMessage = RangeMessage)]
    public int CompletedRibbonSizePercent { get; set; } = 100;
}

/// <summary>How a completed game's card is marked.</summary>
public enum CompletedMarkStyle
{
    Sash,
    Ribbon,
}
