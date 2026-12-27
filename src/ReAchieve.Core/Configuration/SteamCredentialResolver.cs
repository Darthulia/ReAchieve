using ReAchieve.Core.Validation;

namespace ReAchieve.Core.Configuration;

/// <summary>
/// Resolves the API key and SteamID64 from the first source that supplies a non-empty value.
/// Null or empty means "not set here" and falls through to the next source. A non-empty value that fails the
/// format check is reported as <see cref="SecretStatus.Invalid"/> and does not fall through, so a broken
/// higher-priority value is never silently masked by a lower one. Nothing here throws or logs a value.
/// </summary>
public sealed class SteamCredentialResolver : ISteamCredentialResolver
{
    private static readonly SteamApiKeyAttribute KeyFormat = new();
    private static readonly SteamId64Attribute IdFormat = new();

    private readonly ISteamSecretSource[] _sources;

    public SteamCredentialResolver(IEnumerable<ISteamSecretSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        _sources = [.. sources];
    }

    public SecretResolution ResolveApiKey() => Resolve(s => s.GetApiKey(), KeyFormat.IsValid);

    public SecretResolution ResolveSteamId() => Resolve(s => s.GetSteamId(), IdFormat.IsValid);

    private SecretResolution Resolve(Func<ISteamSecretSource, string?> read, Func<object?, bool> isValid)
    {
        foreach (var source in _sources)
        {
            var value = read(source);
            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            return isValid(value)
                ? SecretResolution.Valid(value, source.Name)
                : SecretResolution.Invalid(source.Name);
        }

        return SecretResolution.NotSet;
    }
}
