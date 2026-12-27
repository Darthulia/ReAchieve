namespace ReAchieve.Core.Steam;

public enum ApiKeyTestResult
{
    Accepted,

    Rejected,

    /// <summary>No answer that says anything about the key (network, timeout, server error, unreadable).</summary>
    Unavailable,
}

/// <summary>Asks Steam whether a key that is not saved yet works.</summary>
public interface ISteamApiKeyTester
{
    Task<ApiKeyTestResult> TestApiKeyAsync(string apiKey, string? steamId, CancellationToken cancellationToken = default);
}
