using Microsoft.Extensions.Configuration;
using ReAchieve.Core.Configuration;

namespace ReAchieve.Infrastructure.Configuration;

/// <summary>
/// Reads Steam:ApiKey and Steam:SteamId from <see cref="IConfiguration"/>, which in the Web host layers
/// appsettings.json (empty placeholders), User Secrets (development) and environment variables.
/// </summary>
public sealed class ConfigurationSteamSecretSource(IConfiguration configuration) : ISteamSecretSource
{
    public string Name => "User Secrets or environment";

    public string? GetApiKey() => configuration[$"{SteamOptions.SectionName}:{nameof(SteamOptions.ApiKey)}"];

    public string? GetSteamId() => configuration[$"{SteamOptions.SectionName}:{nameof(SteamOptions.SteamId)}"];
}
