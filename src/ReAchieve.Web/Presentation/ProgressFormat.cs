using System.Globalization;
using ReAchieve.Core.Completion;

namespace ReAchieve.Web.Presentation;

/// <summary>
/// Progress numbers for the progress bar. The percentage comes from <see cref="CompletionRule"/> (rounded down to
/// one decimal, SPEC 5.7), so the bar and the text never disagree with the rest of the app.
/// </summary>
public static class ProgressFormat
{
    /// <summary>The bar's value on a 0 to 100 scale. Zero when the game has no achievements.</summary>
    public static double Value(int unlocked, int total) =>
        (double)(CompletionRule.Percent(unlocked, total) ?? 0m);

    /// <summary>For example "1 of 3 (33.3%)", or "No achievements" when there are none.</summary>
    public static string Label(int unlocked, int total)
    {
        var percent = CompletionRule.Percent(unlocked, total);
        if (percent is null)
        {
            return "No achievements";
        }

        return $"{unlocked.ToString(CultureInfo.InvariantCulture)} of {total.ToString(CultureInfo.InvariantCulture)} "
            + $"({percent.Value.ToString("0.0", CultureInfo.InvariantCulture)}%)";
    }
}
