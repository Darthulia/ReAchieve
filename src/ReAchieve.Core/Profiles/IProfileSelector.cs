namespace ReAchieve.Core.Profiles;

/// <summary>The selection behind <see cref="IActiveProfile"/>, for code that chooses the profile.</summary>
public interface IProfileSelector : IActiveProfile
{
    /// <summary>Makes <paramref name="profileId"/> the active profile. It must be a SteamID64.</summary>
    void Switch(string profileId);
}
