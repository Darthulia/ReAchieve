namespace ReAchieve.RealAccountCheck;

/// <summary>A response header the observer saw. Only allowlisted names are ever printed with their value.</summary>
public sealed record HeaderObservation(string Name, string Value);

/// <summary>
/// One HTTP attempt as seen on the wire (a retried call has several). Nothing here is printed as is: the
/// <see cref="ReportFormatter"/> decides what is safe. <see cref="ErrorText"/> is the raw error string of the
/// response (never a whole body); <see cref="BodyShape"/> is property names only.
/// </summary>
public sealed record AttemptObservation(
    string Endpoint,
    int StatusCode,
    TimeSpan Elapsed,
    IReadOnlyList<string> HeaderNames,
    IReadOnlyList<HeaderObservation> Headers,
    string? BodyShape,
    string? ErrorText);

/// <summary>A counted or yes/no finding, for example "hidden achievements (schema) = 7".</summary>
public sealed record Fact(string Label, string Value);

/// <summary>The outcome of one client call: <see cref="Outcome"/> is a fixed word (see <see cref="Outcomes"/>).</summary>
public sealed record CallFinding(
    string Endpoint,
    string? Role,
    string Outcome,
    TimeSpan Elapsed,
    IReadOnlyList<AttemptObservation> Attempts,
    IReadOnlyList<Fact> Facts);

public sealed record BurstFinding(
    string Role,
    int Requested,
    int Concurrency,
    TimeSpan Spacing,
    int MaxAttempts,
    TimeSpan Elapsed,
    IReadOnlyList<AttemptObservation> Attempts,
    IReadOnlyDictionary<string, int> Outcomes);

/// <summary>Everything the run learned. <see cref="ApiKeyStatus"/> and <see cref="SteamIdStatus"/> are words, never values.</summary>
public sealed record CheckReport(
    string Settings,
    string ApiKeyStatus,
    string SteamIdStatus,
    IReadOnlyList<CallFinding> Calls,
    BurstFinding? Burst,
    string? BurstNote = null);

/// <summary>The fixed vocabulary of call outcomes.</summary>
public static class Outcomes
{
    public const string Ok = "ok";
    public const string NoAchievements = "no-achievements";
    public const string NotFound = "not-found";
    public const string Failed = "failed";
    public const string AuthorizationFailed = "authorization-failed";
    public const string PrivateProfile = "private-profile";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        Ok, NoAchievements, NotFound, Failed, AuthorizationFailed, PrivateProfile,
    };
}

/// <summary>Labels of the facts the paste-back section looks for. Fixed text, so they are safe to print.</summary>
public static class FactLabels
{
    public const string OwnedGames = "owned games (count only)";
    public const string PlayerNamePresent = "profile name present";
    public const string PlayerAvatarPresent = "profile avatar present";
    public const string SchemaAchievements = "achievements (schema)";
    public const string SchemaHidden = "hidden achievements (schema)";
    public const string SchemaHiddenWithText = "hidden with description text (schema)";
    public const string SchemaVisibleWithText = "not hidden with description text (schema)";
    public const string PlayerAchievements = "achievements (player)";
    public const string PlayerUnlocked = "unlocked (player)";
    public const string PlayerWithName = "with name text (player)";
    public const string PlayerWithText = "with description text (player)";
    public const string PlayerHiddenWithText = "hidden with description text (player)";
    public const string PlayerLockedHiddenWithText = "locked hidden with description text (player)";
    public const string PercentEntries = "entries (global percentages)";
    public const string PercentHiddenEntries = "entries for hidden achievements (global percentages)";
    public const string ClientStatus = "HTTP status reported by client";
}
