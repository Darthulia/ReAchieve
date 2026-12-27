using ReAchieve.Core.Validation;

namespace ReAchieve.Core.Profiles;

/// <summary>Guards for profile ids. A profile id is the profile's SteamID64 (SPEC D10).</summary>
public static class ProfileIds
{
    private static readonly SteamId64Attribute Format = new();

    /// <summary>Whether <paramref name="profileId"/> is a SteamID64.</summary>
    public static bool IsValid(string? profileId) => !string.IsNullOrEmpty(profileId) && Format.IsValid(profileId);

    /// <summary>
    /// Throws when <paramref name="profileId"/> is null, empty or not a SteamID64. The message never contains the value.
    /// </summary>
    public static string EnsureValid(string? profileId, string paramName)
    {
        ArgumentException.ThrowIfNullOrEmpty(profileId, paramName);
        if (!Format.IsValid(profileId))
        {
            throw new ArgumentException("A profile id must be a SteamID64.", paramName);
        }

        return profileId;
    }
}
