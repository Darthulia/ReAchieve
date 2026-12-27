namespace ReAchieve.Core.Configuration;

/// <summary>Placeholder for the UI-stored source until the Settings milestone: never has a value.</summary>
public sealed class NullStoredSteamSecretSource : IStoredSteamSecretSource
{
    public string Name => "UI-stored";

    public string? GetApiKey() => null;

    public string? GetSteamId() => null;
}
