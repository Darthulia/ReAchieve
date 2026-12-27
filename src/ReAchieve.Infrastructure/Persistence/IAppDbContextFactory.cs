namespace ReAchieve.Infrastructure.Persistence;

/// <summary>
/// Creates data scopes. Every <see cref="AppDbContext"/> is bound to one profile (or none) for its whole lifetime:
/// its queries on profile-owned data return only that profile's rows, and its writes are stamped with and checked
/// against that profile. Dispose each context after use (short-lived, one unit of work).
/// </summary>
public interface IAppDbContextFactory
{
    /// <summary>
    /// For UI code: binds the context to the profile active right now. A later switch does not affect this context.
    /// With no active profile, the context is bound to none (see <see cref="CreateWithoutProfile"/>).
    /// </summary>
    AppDbContext CreateForActiveProfile();

    /// <summary>
    /// For background work such as a refresh: binds the context to the named profile, whatever the UI has selected.
    /// The profile id must be a SteamID64.
    /// </summary>
    AppDbContext CreateForProfile(string profileId);

    /// <summary>
    /// For non-profile data only (profile list, settings, migrations): profile-owned queries return no rows and
    /// writing profile-owned rows throws <see cref="ProfileIsolationException"/>.
    /// </summary>
    AppDbContext CreateWithoutProfile();
}
