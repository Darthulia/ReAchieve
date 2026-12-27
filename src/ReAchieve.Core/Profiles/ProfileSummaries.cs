using ReAchieve.Core.Configuration;
using ReAchieve.Core.Steam;

namespace ReAchieve.Core.Profiles;

/// <summary>
/// The name and avatar of one profile, fetched with a time limit. They are only for display, so no Steam problem
/// throws: <c>Problem</c> is a fixed word or an exception type name without the SteamID, safe to log, and null when
/// Steam answered (<c>Summary</c> is then null if it knows no such profile).
/// </summary>
internal static class ProfileSummaries
{
    /// <summary>How long a fetch may take, retries included.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public static async Task<(PlayerSummary? Summary, string? Problem)> FetchAsync(
        string profileId,
        ISteamCredentialResolver credentials,
        Func<ISteamApiClient> steamClient,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (credentials.ResolveApiKey().Status != SecretStatus.Valid)
        {
            return (null, "NoApiKey");
        }

        using var timeout = new CancellationTokenSource(Timeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            return (await steamClient().GetPlayerSummaryAsync(profileId, linked.Token), null);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, error.GetType().Name);
        }
    }
}
