using ReAchieve.Core.Domain;

namespace ReAchieve.Core.Refresh;

/// <summary>
/// One tracked bulk run. Safe to call from parallel game tasks. After <see cref="Finish"/> every call is ignored.
/// Disposing without finishing records the run as failed, so the progress never stays "running".
/// </summary>
public sealed class RefreshRun : IDisposable
{
    private readonly RefreshProgressService _service;

    internal RefreshRun(RefreshProgressService service) => _service = service;

    public void SetTotal(int total)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(total);
        _service.Update(this, p => p with { Total = total });
    }

    /// <summary>Games left out of this run because their playtime had not changed.</summary>
    public void SetSkipped(int skipped)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(skipped);
        _service.Update(this, p => p with { Skipped = skipped });
    }

    public void GameStarted(string name) => _service.Update(this, p => p with { CurrentGame = name });

    public void GameFinished(bool failed) =>
        _service.Update(this, p => p with { Done = p.Done + 1, Failed = p.Failed + (failed ? 1 : 0) });

    /// <summary>A game already counted as finished could not be saved after all.</summary>
    public void GameUnsaved() => _service.Update(this, p => p with { Failed = p.Failed + 1 });

    /// <exception cref="ArgumentOutOfRangeException"><paramref name="outcome"/> is <see cref="RefreshOutcome.Running"/>.</exception>
    public void Finish(RefreshOutcome outcome, string? message = null)
    {
        if (outcome == RefreshOutcome.Running)
        {
            throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "A finished run is not running.");
        }

        _service.Finish(this, outcome, message);
    }

    public void Dispose() => _service.Finish(this, RefreshOutcome.Failed, null);
}
