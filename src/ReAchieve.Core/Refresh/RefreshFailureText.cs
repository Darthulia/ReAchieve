namespace ReAchieve.Core.Refresh;

/// <summary>
/// The plain-words explanations of a refresh that did not succeed (SPEC 5.4, 5.6): the "refresh failed" message and the
/// summary carry the same text. Never contains a key or a SteamID.
/// </summary>
internal static class RefreshFailureText
{
    public const string Title = "Refresh failed";

    public const string Unexpected = "The refresh stopped because of an unexpected error. See the log file for details.";

    private const string Unchanged = " No saved data was changed.";

    public const string PrivateProfile =
        "Steam returned no games because the profile's game details are private. Set \"Game details\" to Public in "
        + "your Steam privacy settings, then refresh again." + Unchanged;

    private const string RefusalCauses =
        " Usually the API key is missing, wrong or revoked, or the profile's game details are not public. "
        + "Check both, then refresh again." + Unchanged;

    public static string Refused => "Steam refused the request." + RefusalCauses;

    public static string RefusedFor(string game) => $"Steam refused the request for {game}." + RefusalCauses;

    public static string Suspect(int found, int known, int thresholdPercent) => FormattableString.Invariant(
        $"Steam listed only {found} of the {known} games already saved, below the limit of {thresholdPercent}%, so the list looks wrong. The profile may be private or Steam may be having trouble. The limit can be changed on the settings page.")
        + Unchanged;

    public static string EveryGameFailed(int games) => FormattableString.Invariant(
        $"None of the {games} games could be checked. Steam or your network connection may be down. Try again later, and see the log file if it keeps happening.")
        + Unchanged;

    public static string EverySaveFailed(int games) => FormattableString.Invariant(
        $"None of the {games} games could be checked: saving the results failed. The disk may be full, or the database locked or read-only. See the log file for details.")
        + Unchanged;

    // Texts of a per-game refresh. GameRefused is used only when the owned list still answers, so neither the key nor
    // the profile as a whole is known to be at fault.
    public static string GameRefused(string game) =>
        $"Steam refused the request for {game}, but the API key and the list of owned games still work. If this "
        + "happens for other games too, check that the profile's game details are public." + Unchanged;

    public static string GameNotListed(string game) =>
        $"{game} was not checked: it is not in the list of games Steam returns for this profile. It may have been "
        + "removed from the account." + Unchanged;

    public static string GameFailed(string game, string reason) => $"{game} could not be checked. {reason}" + Unchanged;

    public static string GameNotSaved(string game) =>
        $"{game} could not be checked: saving the result failed. The disk may be full, or the database locked or "
        + "read-only. See the log file for details." + Unchanged;

    /// <param name="steamMessage">The fixed, redacted text of a Steam exception.</param>
    public static string SteamFailed(string steamMessage) => steamMessage + Unchanged;
}
