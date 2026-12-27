namespace ReAchieve.Core.Configuration;

/// <summary>
/// One place a Steam API key and SteamID64 can come from. Return null (or an empty string) for "not set here".
/// Sources are consulted in priority order by <see cref="ISteamCredentialResolver"/>.
/// </summary>
public interface ISteamSecretSource
{
    /// <summary>Short, non-secret name used in diagnostics, for example "UserSecrets or environment".</summary>
    string Name { get; }

    string? GetApiKey();

    string? GetSteamId();
}
