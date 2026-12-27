using ReAchieve.Core.Profiles;

namespace ReAchieve.Infrastructure.Persistence;

/// <summary>
/// The profile selected in the UI, one per app (a singleton). Switching only changes which profile new data scopes
/// use; it never deletes or changes data, and data scopes already open keep their profile. The selection is kept
/// in memory; <see cref="ProfileService"/> stores it, and <see cref="ConfiguredProfileSetup"/> restores it.
/// </summary>
public sealed class ActiveProfileState : IProfileSelector
{
    private volatile string? _profileId;

    public string? ProfileId => _profileId;

    /// <inheritdoc/>
    public void Switch(string profileId) => _profileId = ProfileIds.EnsureValid(profileId, nameof(profileId));
}
