using ReAchieve.Core.Settings;

namespace ReAchieve.Core.Steam;

/// <summary>
/// Hands the saved settings to the Steam client (SPEC 5.4, 5.7): concurrency, delay between batches, attempts and
/// backoff base. A refresh calls <see cref="Apply"/> once, before its first Steam call; the values hold until the
/// next call and are used by every later request.
/// </summary>
public interface ISteamRequestSettings
{
    void Apply(AppSettings settings);
}
