using ReAchieve.Core.Domain;
using ReAchieve.Core.Refresh;

namespace ReAchieve.Web.Presentation;

/// <summary>English wording for the progress and result of a bulk refresh (SPEC 5.3).</summary>
public static class RefreshText
{
    /// <summary>One line about the running refresh, or null when none runs.</summary>
    public static string? Progress(RefreshProgress state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state is not { IsRunning: true, Mode: { } mode })
        {
            return null;
        }

        if (state.Total == 0)
        {
            return $"{Name(mode)}: reading the list of games";
        }

        var text = FormattableString.Invariant($"{Name(mode)}: {state.Done} of {state.Total} games");
        if (state.Skipped > 0)
        {
            text += FormattableString.Invariant($", {state.Skipped} skipped");
        }

        return state.Failed == 0
            ? text
            : FormattableString.Invariant($"{text}, {state.Failed} could not be checked");
    }

    /// <summary>One or two sentences about a finished refresh.</summary>
    public static string Result(RefreshResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var name = Name(result.Mode);
        return result.Outcome switch
        {
            RefreshOutcome.Succeeded => FormattableString.Invariant(
                $"{name} finished: {result.Done} games checked, {result.Failed} could not be checked.")
                + (result.Skipped > 0
                    ? FormattableString.Invariant($" {result.Skipped} skipped, playtime unchanged.")
                    : ""),
            RefreshOutcome.Aborted => WithReason($"{name} stopped.", result.Message),
            RefreshOutcome.Failed => WithReason($"{name} failed.", result.Message),
            RefreshOutcome.Cancelled => WithReason($"{name} was cancelled.", result.Message),
            _ => throw new ArgumentOutOfRangeException(nameof(result), result.Outcome, "The refresh has not finished."),
        };
    }

    private static string Name(RefreshMode mode) => mode switch
    {
        RefreshMode.Hard => "Hard refresh",
        RefreshMode.Soft => "Soft refresh",
        RefreshMode.Retry => "Retry of failed games",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Only bulk refreshes are shown."),
    };

    private static string WithReason(string first, string? reason) => reason is null ? first : $"{first} {reason}";
}
