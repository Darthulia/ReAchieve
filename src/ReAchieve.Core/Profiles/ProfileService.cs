using ReAchieve.Core.Configuration;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;

namespace ReAchieve.Core.Profiles;

/// <summary>What <see cref="ProfileService.AddAsync"/> did.</summary>
public enum AddProfileResult
{
    /// <summary>The text is not a SteamID64.</summary>
    Invalid,

    /// <summary>The profile is in the list already.</summary>
    Duplicate,

    /// <summary>Steam knows no such profile; nothing was added.</summary>
    UnknownProfile,

    /// <summary>Added with its name and avatar.</summary>
    Added,

    /// <summary>Added, but the name and avatar could not be fetched; the next start tries again.</summary>
    AddedWithoutName,
}

/// <summary>Adds, lists and switches the owner's profiles (SPEC 5.1, 5.5). Nothing here deletes data.</summary>
public sealed class ProfileService(
    IProfileStore profiles,
    IProfileSelector selection,
    ISteamCredentialResolver credentials,
    Func<ISteamApiClient> steamClient,
    TimeProvider time)
{
    public Task<IReadOnlyList<Profile>> ListAsync(CancellationToken cancellationToken = default) =>
        profiles.ListAsync(cancellationToken);

    /// <summary>Adds the profile, and selects it if none is selected.</summary>
    public async Task<AddProfileResult> AddAsync(string? steamId, CancellationToken cancellationToken = default)
    {
        var profileId = steamId?.Trim();
        if (string.IsNullOrEmpty(profileId) || !ProfileIds.IsValid(profileId))
        {
            return AddProfileResult.Invalid;
        }

        if (await profiles.ExistsAsync(profileId, cancellationToken))
        {
            return AddProfileResult.Duplicate;
        }

        var (summary, problem) = await ProfileSummaries.FetchAsync(
            profileId, credentials, steamClient, time, cancellationToken);
        if (summary is null && problem is null)
        {
            return AddProfileResult.UnknownProfile;
        }

        await profiles.AddAsync(
            new Profile
            {
                ProfileId = profileId,
                PersonaName = summary?.DisplayName,
                AvatarUrl = summary?.AvatarUrl,
                AddedAt = time.GetUtcNow().UtcDateTime,
            },
            cancellationToken);

        if (selection.ProfileId is null)
        {
            await SwitchAsync(profileId, cancellationToken);
        }

        return summary is null ? AddProfileResult.AddedWithoutName : AddProfileResult.Added;
    }

    /// <summary>Makes a listed profile the active one and remembers it; false for one that is not listed.</summary>
    public async Task<bool> SwitchAsync(string profileId, CancellationToken cancellationToken = default)
    {
        if (!await profiles.ExistsAsync(profileId, cancellationToken))
        {
            return false;
        }

        await profiles.SelectAsync(profileId, cancellationToken);
        selection.Switch(profileId);
        return true;
    }
}
