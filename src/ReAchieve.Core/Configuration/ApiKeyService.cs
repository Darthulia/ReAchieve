using ReAchieve.Core.Profiles;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Validation;

namespace ReAchieve.Core.Configuration;

public enum ApiKeySaveResult
{
    Saved,

    InvalidFormat,

    /// <summary>Steam refused the key.</summary>
    Rejected,

    /// <summary>Steam could not be asked, so the key is not saved.</summary>
    TestFailed,
}

/// <summary>
/// "Configure new" for the API key (SPEC 5.1): format check, then a test call against Steam, then save. Anything but a
/// successful test leaves the old key as it was. Nothing here logs or returns the value.
/// </summary>
public sealed class ApiKeyService(
    ISteamApiKeyTester tester, IApiKeyStore store, IActiveProfile activeProfile, ISteamCredentialResolver credentials)
{
    private static readonly SteamApiKeyAttribute Format = new();

    public async Task<ApiKeySaveResult> SaveAsync(string? apiKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(apiKey) || !Format.IsValid(apiKey))
        {
            return ApiKeySaveResult.InvalidFormat;
        }

        var steamId = activeProfile.ProfileId ?? credentials.ResolveSteamId().Value;
        switch (await tester.TestApiKeyAsync(apiKey, steamId, cancellationToken))
        {
            case ApiKeyTestResult.Accepted:
                await store.SaveAsync(apiKey, cancellationToken);
                return ApiKeySaveResult.Saved;
            case ApiKeyTestResult.Rejected:
                return ApiKeySaveResult.Rejected;
            case ApiKeyTestResult.Unavailable:
            default:
                return ApiKeySaveResult.TestFailed;
        }
    }
}
