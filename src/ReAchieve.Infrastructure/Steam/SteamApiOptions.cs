namespace ReAchieve.Infrastructure.Steam;

/// <summary>Configuration section "SteamApi": base address and timeout of the Steam Web API client.</summary>
public sealed class SteamApiOptions
{
    public const string SectionName = "SteamApi";

    public Uri BaseAddress { get; set; } = new("https://api.steampowered.com/");

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);
}
