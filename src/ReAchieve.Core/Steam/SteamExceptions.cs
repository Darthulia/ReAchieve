using ReAchieve.Core.Security;

namespace ReAchieve.Core.Steam;

/// <summary>
/// A failed Steam call. Messages are fixed text and never contain the request URL; as a second line of defence every
/// message passes through <see cref="SecretRedactor"/> here, in the one place all Steam exceptions are created, and no
/// inner exception is ever attached.
/// </summary>
public class SteamApiException : Exception
{
    public SteamApiException(string message, int? statusCode = null)
        : base(SecretRedactor.Redact(message))
    {
        StatusCode = statusCode;
    }

    public int? StatusCode { get; }
}

/// <summary>The key is missing or Steam rejected it (HTTP 401 or 403). Aborts a refresh (SPEC 5.4).</summary>
public sealed class SteamAuthorizationException : SteamApiException
{
    public SteamAuthorizationException(string message, int? statusCode = null)
        : base(message, statusCode)
    {
    }
}

/// <summary>The profile is private, so Steam returned no game data. Aborts a refresh (SPEC 5.4).</summary>
public sealed class SteamPrivateProfileException : SteamApiException
{
    public SteamPrivateProfileException()
        : base("The Steam profile's game details are private.")
    {
    }
}
