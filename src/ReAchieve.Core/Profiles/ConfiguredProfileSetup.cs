using ReAchieve.Core.Configuration;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;

namespace ReAchieve.Core.Profiles;

/// <summary>What <see cref="ConfiguredProfileSetup"/> did with the configured SteamID.</summary>
public enum ConfiguredProfileOutcome
{
    /// <summary>No SteamID is configured.</summary>
    NotConfigured,

    /// <summary>The configured value is not a SteamID64.</summary>
    Invalid,

    /// <summary>The profile was added to the list.</summary>
    Added,

    /// <summary>The profile was in the list before.</summary>
    AlreadyListed,
}

/// <summary>
/// <see cref="SummaryProblem"/> says why the name and avatar are still missing, or is null. It is a fixed word or an
/// exception type name and never contains the SteamID, so it is safe to log.
/// </summary>
public sealed record ConfiguredProfileResult(ConfiguredProfileOutcome Outcome, string? SummaryProblem = null);

/// <summary>
/// Sets up the selected profile at startup (#106, #43, SPEC 5.1): restores the selection of the last run, puts the
/// configured SteamID64 in the profile list, and selects it if nothing is selected. Run it after the database is
/// migrated and before anything reads the selection. Names and avatars still missing are fetched while a key is set;
/// a failed fetch leaves the profile without them.
/// </summary>
public sealed class ConfiguredProfileSetup(
    ISteamCredentialResolver credentials,
    IProfileStore profiles,
    IProfileSelector selection,
    Func<ISteamApiClient> steamClient,
    TimeProvider time)
{
    public async Task<ConfiguredProfileResult> RunAsync(CancellationToken cancellationToken = default)
    {
        if (selection.ProfileId is null
            && (await profiles.ListAsync(cancellationToken)).FirstOrDefault(p => p.IsSelected) is { } last)
        {
            selection.Switch(last.ProfileId);
        }

        var outcome = await AddConfiguredAsync(cancellationToken);

        string? problem = null;
        foreach (var profile in await profiles.ListAsync(cancellationToken))
        {
            if (profile.PersonaName is null)
            {
                problem = await FetchSummaryAsync(profile.ProfileId, cancellationToken) ?? problem;
            }
        }

        return new ConfiguredProfileResult(outcome, problem);
    }

    private async Task<ConfiguredProfileOutcome> AddConfiguredAsync(CancellationToken cancellationToken)
    {
        var configured = credentials.ResolveSteamId();
        if (configured.Value is not { } profileId)
        {
            return configured.Status == SecretStatus.Invalid
                ? ConfiguredProfileOutcome.Invalid
                : ConfiguredProfileOutcome.NotConfigured;
        }

        var outcome = ConfiguredProfileOutcome.AlreadyListed;
        if (!await profiles.ExistsAsync(profileId, cancellationToken))
        {
            await profiles.AddAsync(
                new Profile { ProfileId = profileId, AddedAt = time.GetUtcNow().UtcDateTime }, cancellationToken);
            outcome = ConfiguredProfileOutcome.Added;
        }

        if (selection.ProfileId is null)
        {
            selection.Switch(profileId);
        }

        return outcome;
    }

    // Null when the name and avatar were saved.
    private async Task<string?> FetchSummaryAsync(string profileId, CancellationToken cancellationToken)
    {
        var (summary, problem) = await ProfileSummaries.FetchAsync(
            profileId, credentials, steamClient, time, cancellationToken);
        if (summary is null)
        {
            return problem ?? "UnknownProfile";
        }

        await profiles.SetSummaryAsync(profileId, summary.DisplayName, summary.AvatarUrl, cancellationToken);
        return null;
    }
}
