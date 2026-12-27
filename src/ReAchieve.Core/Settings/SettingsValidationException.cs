namespace ReAchieve.Core.Settings;

/// <summary>Settings that break a rule were refused. The messages name the setting and the rule.</summary>
public sealed class SettingsValidationException(IReadOnlyList<string> errors)
    : Exception("Invalid settings: " + string.Join(" ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
