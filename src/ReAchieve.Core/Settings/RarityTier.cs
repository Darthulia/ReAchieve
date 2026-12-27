using System.Text.Json;

namespace ReAchieve.Core.Settings;

/// <summary>A rarity band the owner defines (SPEC 5.7).</summary>
/// <param name="Under">A global unlock % under this belongs to the tier, unless a lower tier takes it.</param>
/// <param name="Color">As <c>#rrggbb</c>.</param>
public sealed record RarityTier(string Name, double Under, string Color);

/// <summary>The tiers as they are kept in <see cref="AppSettings.RarityTiers"/>. What no tier takes is common.</summary>
public static class RarityTiers
{
    public const int Maximum = 8;

    /// <summary>Stands for "no tier takes it"; it has no colour of its own.</summary>
    public static readonly RarityTier Common = new("Common", double.PositiveInfinity, string.Empty);

    public static readonly string Default = Format(
    [
        new("Legendary", 1, "#e8801c"),
        new("Epic", 5, "#9d7af0"),
        new("Rare", 20, "#4a9ae8"),
    ]);

    public static string Format(IEnumerable<RarityTier> tiers) => JsonSerializer.Serialize(tiers.OrderBy(t => t.Under));

    /// <summary>The tiers, lowest first; null when the text cannot be read.</summary>
    public static IReadOnlyList<RarityTier>? Parse(string? text)
    {
        try
        {
            var tiers = JsonSerializer.Deserialize<List<RarityTier>>(text ?? string.Empty);
            return tiers is null || tiers.Contains(null!) ? null : [.. tiers.OrderBy(t => t.Under)];
        }
        catch (JsonException)
        {
            return null;
        }
    }
}