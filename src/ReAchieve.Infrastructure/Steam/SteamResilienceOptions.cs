namespace ReAchieve.Infrastructure.Steam;

/// <summary>
/// Retry, rate-limit and concurrency settings for the Steam HttpClient (SPEC 5.4, R3). Read through
/// <c>IOptionsMonitor</c>, so a change (later: the settings page) rebuilds the pipeline and applies to the next
/// request without a restart. Out-of-range values are clamped, never thrown on.
/// </summary>
public sealed class SteamResilienceOptions
{
    /// <summary>Total attempts including the first (default 3, minimum 1).</summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>Wait before the second attempt; doubles for each further attempt unless Retry-After is given.</summary>
    public TimeSpan BaseDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Upper bound for any single retry wait, including a server-supplied Retry-After.</summary>
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>Most requests in flight at once (default 4, minimum 1). A request holds its slot while it is retried.</summary>
    public int MaxConcurrency { get; set; } = 4;

    /// <summary>
    /// Short pause after each request, taken while it still holds its concurrency slot. This spaces out the batches
    /// the refresh engine sends; zero disables it.
    /// </summary>
    public TimeSpan RequestSpacing { get; set; } = TimeSpan.FromMilliseconds(250);
}
