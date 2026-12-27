namespace ReAchieve.Core.Profiles;

/// <summary>
/// The profile the owner has selected in the UI (SPEC 5.5, D10). Null when no profile is selected.
/// Code that works on one profile regardless of the UI (for example a background refresh) does not use this;
/// it names its profile explicitly when it opens its data scope.
/// </summary>
public interface IActiveProfile
{
    string? ProfileId { get; }
}
