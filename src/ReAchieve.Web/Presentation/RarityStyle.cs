using ReAchieve.Core.Settings;

namespace ReAchieve.Web.Presentation;

/// <summary>The name and row colour of a rarity tier. Common and unknown rows have no colour.</summary>
public static class RarityStyle
{
    public static string Label(RarityTier? tier) => tier?.Name ?? string.Empty;

    public static string? RowClass(RarityTier? tier) => Colored(tier) ? "rarity-row" : null;

    // The tint is the same colour at 28% opacity.
    public static string? RowStyle(RarityTier? tier) =>
        Colored(tier) ? $"--sad-rarity: {tier!.Color}; --sad-rarity-tint: {tier.Color}47;" : null;

    private static bool Colored(RarityTier? tier) => tier is not null && tier != RarityTiers.Common;
}