namespace ReAchieve.Infrastructure.Configuration;

/// <summary>
/// Shape of the "Steam" configuration section. In the repo both values are empty placeholders; real values
/// come from User Secrets (development) or the environment variables Steam__ApiKey and Steam__SteamId.
/// </summary>
public sealed class SteamOptions
{
    public const string SectionName = "Steam";

    public string ApiKey { get; set; } = string.Empty;

    public string SteamId { get; set; } = string.Empty;
}
