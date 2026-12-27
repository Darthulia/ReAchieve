namespace ReAchieve.Core.Domain;

/// <summary>
/// Marks data that belongs to one profile (SPEC D10, 5.5). Every type with this marker gets the profile query
/// filter, and writes are stamped with (and checked against) the profile of the data scope. Leave
/// <see cref="ProfileId"/> empty on new rows; the data scope fills it in.
/// </summary>
public interface IProfileOwned
{
    /// <summary>The owning profile's SteamID64.</summary>
    string ProfileId { get; set; }
}
