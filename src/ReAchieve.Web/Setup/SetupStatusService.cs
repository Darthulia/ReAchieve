using ReAchieve.Core.Configuration;

namespace ReAchieve.Web.Setup;

/// <summary>
/// The "is configured" decision (SPEC 5.1): the app is configured when the API key resolves to a valid value.
/// Only the status is exposed, never the key, so nothing here can reach the browser. Read on every call, so a value
/// changed in the stored source takes effect without a restart.
/// </summary>
public sealed class SetupStatusService(ISteamCredentialResolver resolver)
{
    public SecretStatus ApiKeyStatus => resolver.ResolveApiKey().Status;

    public bool IsApiKeyConfigured => ApiKeyStatus == SecretStatus.Valid;
}
