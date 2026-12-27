namespace ReAchieve.Core.Domain;

/// <summary>
/// A profile the owner added (SPEC 5.1, 5.5). This is the profile list, a non-profile table: it is never filtered.
/// </summary>
public class Profile
{
    /// <summary>The profile's SteamID64; also the <c>ProfileId</c> of all data it owns.</summary>
    public string ProfileId { get; set; } = string.Empty;

    public string? PersonaName { get; set; }

    public string? AvatarUrl { get; set; }

    /// <summary>Whether this was the profile selected last; the selection is restored at startup.</summary>
    public bool IsSelected { get; set; }

    /// <summary>When the profile was added (UTC).</summary>
    public DateTime AddedAt { get; set; }
}
