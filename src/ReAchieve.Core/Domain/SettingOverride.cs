namespace ReAchieve.Core.Domain;

/// <summary>One saved setting that differs from its default. A non-profile table: it is never filtered.</summary>
public class SettingOverride
{
    /// <summary>The setting's property name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The value in invariant text form.</summary>
    public string Value { get; set; } = string.Empty;
}
