using ReAchieve.Core.Domain;

namespace ReAchieve.Core.Stores;

/// <summary>The profile list (SPEC 5.5), which belongs to no profile. It also keeps the selected profile.</summary>
public interface IProfileStore
{
    /// <summary>Whether a profile with this id (a SteamID64) is in the list.</summary>
    Task<bool> ExistsAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>The profile with this id, or null.</summary>
    Task<Profile?> FindAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>All profiles, in the order they were added.</summary>
    Task<IReadOnlyList<Profile>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Marks this profile, and no other, as the selected one; an unknown id leaves none marked.</summary>
    Task SelectAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>Adds a profile that is not in the list. Its id must be a SteamID64.</summary>
    Task AddAsync(Profile profile, CancellationToken cancellationToken = default);

    /// <summary>Stores the name and avatar of a listed profile; an unknown id changes nothing.</summary>
    Task SetSummaryAsync(
        string profileId, string personaName, string? avatarUrl, CancellationToken cancellationToken = default);
}
