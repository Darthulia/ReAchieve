using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;

namespace ReAchieve.Web.ViewModels;

/// <summary>
/// The profile switcher and the profile section of Settings (SPEC 5.1, 5.7). One per circuit, so that the switcher
/// follows what the section adds.
/// </summary>
public sealed class ProfilesViewModel(ProfileService service, IActiveProfile activeProfile)
{
    public event Action? Changed;

    public IReadOnlyList<Profile> Profiles { get; private set; } = [];

    public string? SelectedId => activeProfile.ProfileId;

    /// <summary>What is typed in the add form.</summary>
    public string NewSteamId { get; set; } = string.Empty;

    public bool IsAdding { get; private set; }

    /// <summary>What the last add did; null before one.</summary>
    public AddProfileResult? Result { get; private set; }

    public static string Name(Profile profile) => profile.PersonaName ?? "Unnamed profile";

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        Profiles = await service.ListAsync(cancellationToken);
        Changed?.Invoke();
    }

    public async Task AddAsync(CancellationToken cancellationToken = default)
    {
        if (IsAdding)
        {
            return;
        }

        IsAdding = true;
        Result = null;
        try
        {
            Result = await service.AddAsync(NewSteamId, cancellationToken);
            NewSteamId = string.Empty;
            await LoadAsync(cancellationToken);
        }
        finally
        {
            IsAdding = false;
        }
    }

    /// <summary>True when the active profile changed, so that the page has to be loaded again.</summary>
    public async Task<bool> SwitchAsync(string? profileId, CancellationToken cancellationToken = default) =>
        profileId is not null
        && profileId != activeProfile.ProfileId
        && await service.SwitchAsync(profileId, cancellationToken);
}
