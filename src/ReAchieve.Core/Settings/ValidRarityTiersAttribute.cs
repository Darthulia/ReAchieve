using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace ReAchieve.Core.Settings;

/// <summary>Checks <see cref="AppSettings.RarityTiers"/>. The colour is put into a style, so only #rrggbb passes.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed partial class ValidRarityTiersAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        var error = Check(RarityTiers.Parse(value as string));
        return error is null
            ? ValidationResult.Success
            : new ValidationResult(error, [nameof(AppSettings.RarityTiers)]);
    }

    private static string? Check(IReadOnlyList<RarityTier>? tiers) => tiers switch
    {
        null => "The rarity tiers cannot be read.",
        { Count: > RarityTiers.Maximum } => $"There can be at most {RarityTiers.Maximum} rarity tiers.",
        _ when tiers.Any(t => string.IsNullOrWhiteSpace(t.Name)) => "Every rarity tier needs a name.",
        _ when tiers.Any(t => !(t.Under > 0 && t.Under <= 100)) => "Every rarity percentage must be above 0 and at most 100.",
        _ when tiers.Select(t => t.Under).Distinct().Count() != tiers.Count => "Two rarity tiers cannot have the same percentage.",
        _ when tiers.Any(t => t.Color is null || !HexColor().IsMatch(t.Color)) => "A rarity colour must be written as #rrggbb.",
        _ => null,
    };

    [GeneratedRegex(@"\A#[0-9a-fA-F]{6}\z")]
    private static partial Regex HexColor();
}