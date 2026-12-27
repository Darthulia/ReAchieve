using System.ComponentModel.DataAnnotations;

namespace ReAchieve.Core.Settings;

public static class AppSettingsValidator
{
    /// <summary>
    /// Returns every broken rule, or nothing when the settings are valid. The rarity order is checked only once all
    /// single values are within range.
    /// </summary>
    public static IReadOnlyList<ValidationResult> Validate(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(settings, new ValidationContext(settings), results, validateAllProperties: true);
        return results;
    }
}
