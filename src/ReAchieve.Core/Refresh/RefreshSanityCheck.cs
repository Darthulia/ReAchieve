namespace ReAchieve.Core.Refresh;

/// <summary>The sanity check of a hard refresh (SPEC 5.4, R5).</summary>
public static class RefreshSanityCheck
{
    /// <summary>
    /// True when the list holds fewer than the threshold share of the known games; exactly the share is accepted.
    /// With no known games nothing is suspect.
    /// </summary>
    /// <param name="found">Known games that are in the new list. Games new to us do not count.</param>
    /// <param name="known">Games already stored for the profile.</param>
    /// <param name="thresholdPercent">0 to 100; 0 turns the check off.</param>
    public static bool IsSuspect(int found, int known, int thresholdPercent) =>
        found * 100L < known * (long)thresholdPercent;
}
