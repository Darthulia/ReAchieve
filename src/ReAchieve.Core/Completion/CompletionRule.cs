namespace ReAchieve.Core.Completion;

/// <summary>
/// The completion rule (SPEC 5.7). Pure arithmetic with integers only, so no floating-point rounding surprises:
/// the percentage is rounded down to one decimal, so 99.96% shows as 99.9 and never as 100.0.
/// </summary>
public static class CompletionRule
{
    /// <summary>
    /// Unlocked divided by total as a percentage, rounded down to one decimal. Returns null when the game has no
    /// achievements (<paramref name="total"/> is 0), because no percentage exists then.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="total"/> is negative, <paramref name="unlocked"/> is negative, or <paramref name="unlocked"/>
    /// is greater than <paramref name="total"/>.
    /// </exception>
    public static decimal? Percent(int unlocked, int total)
    {
        Validate(unlocked, total);
        if (total == 0)
        {
            return null;
        }

        // Tenths of a percent, rounded down. The arithmetic is done in long so int.MaxValue * 1000 cannot overflow.
        var tenths = (int)((long)unlocked * 1000 / total);

        // A decimal with scale 1 keeps the trailing zero: 100.0 and 0.0 print with one decimal.
        return new decimal(tenths, 0, 0, isNegative: false, scale: 1);
    }

    /// <summary>
    /// True only when the game has achievements and all of them are unlocked. A game with no achievements is not
    /// completed.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Same conditions as <see cref="Percent"/>.</exception>
    public static bool IsCompleted(int unlocked, int total)
    {
        Validate(unlocked, total);
        return total > 0 && unlocked == total;
    }

    private static void Validate(int unlocked, int total)
    {
        if (total < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(total), total, "The total cannot be negative.");
        }

        if (unlocked < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(unlocked), unlocked, "The unlocked count cannot be negative.");
        }

        if (unlocked > total)
        {
            throw new ArgumentOutOfRangeException(nameof(unlocked), unlocked, "The unlocked count cannot exceed the total.");
        }
    }
}
