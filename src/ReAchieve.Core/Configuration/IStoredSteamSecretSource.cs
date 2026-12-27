namespace ReAchieve.Core.Configuration;

/// <summary>
/// Extension point for the UI-stored, encrypted key (added in the Settings milestone). It has the highest
/// priority: register it before every other <see cref="ISteamSecretSource"/>.
/// </summary>
public interface IStoredSteamSecretSource : ISteamSecretSource
{
}
