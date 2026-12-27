namespace ReAchieve.Core.Configuration;

/// <summary>What the database holds for the API key saved in the UI.</summary>
public enum StoredKeyState
{
    None,

    Readable,

    /// <summary>A key is stored but cannot be decrypted here, for example after moving the database (SPEC 5.1).</summary>
    Unreadable,
}

/// <summary>The API key saved in the UI. Write-only for callers: the value is read back only by the credential resolver.</summary>
public interface IApiKeyStore
{
    StoredKeyState ReadState();

    Task SaveAsync(string apiKey, CancellationToken cancellationToken = default);
}
