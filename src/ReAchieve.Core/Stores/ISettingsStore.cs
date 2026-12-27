using ReAchieve.Core.Settings;

namespace ReAchieve.Core.Stores;

/// <summary>
/// The settings in effect: the defaults with the saved overrides on top (SPEC 5.7). Global, not per profile. Nothing
/// is cached, so a refresh that reads once at its start gets the current values without a restart.
/// </summary>
public interface ISettingsStore
{
    /// <summary>
    /// Returns a new, valid copy. A stored value that can no longer be used gives way to its default.
    /// </summary>
    /// <exception cref="SettingsValidationException">The configured defaults are themselves invalid.</exception>
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Saves the values that differ from the defaults and drops the other overrides.</summary>
    /// <exception cref="SettingsValidationException">A value breaks a rule; nothing is saved.</exception>
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);

    /// <summary>Removes every override ("Reset to defaults").</summary>
    Task ResetAsync(CancellationToken cancellationToken = default);
}
