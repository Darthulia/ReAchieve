namespace ReAchieve.Core.Configuration;

public interface ISteamCredentialResolver
{
    SecretResolution ResolveApiKey();

    SecretResolution ResolveSteamId();
}
