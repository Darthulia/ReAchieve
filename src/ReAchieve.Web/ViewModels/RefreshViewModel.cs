using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Refresh;
using ReAchieve.Web.Presentation;

namespace ReAchieve.Web.ViewModels;

/// <summary>
/// The refresh buttons of the Home page and their live progress (SPEC 5.3, 5.7). Progress is app-wide, so a refresh
/// started by the daily job or another tab shows too. <see cref="Changed"/> and <see cref="Finished"/> are raised on
/// whichever thread the refresh reports from: a component must switch to its own context. Dispose stops the updates,
/// never the refresh.
/// </summary>
public sealed partial class RefreshViewModel(
    IRefreshService refresh,
    RefreshProgressService progress,
    IActiveProfile activeProfile,
    ILogger<RefreshViewModel> logger) : IDisposable
{
    public const string NoProfileMessage = "No profile is selected, so there is nothing to refresh.";

    public const string ErrorMessage = "The refresh stopped because of an unexpected error. See the log file.";

    private volatile RefreshProgress _state = progress.Current;
    private IDisposable? _subscription;

    /// <summary>Raised after every change of what is shown.</summary>
    public event Action? Changed;

    /// <summary>Raised when a bulk refresh ends, so that the page can read its data again.</summary>
    public event Action? Finished;

    public bool IsRunning => _state.IsRunning;

    public int Done => _state.Done;

    public int Total => _state.Total;

    public string? CurrentGame => _state.CurrentGame;

    public string? ProgressText => RefreshText.Progress(_state);

    /// <summary>The last finished bulk refresh since the app started, or null while one runs or before the first.</summary>
    public string? ResultText => _state is { IsRunning: false, LastResult: { } result } ? RefreshText.Result(result) : null;

    public bool ResultIsError => _state.LastResult?.Outcome is RefreshOutcome.Aborted or RefreshOutcome.Failed;

    /// <summary>Why the latest click did nothing or went wrong, or null.</summary>
    public string? Message { get; private set; }

    /// <summary>Starts following the progress. Calling it again has no effect.</summary>
    public void Watch() => _subscription ??= progress.Subscribe(OnProgress);

    /// <summary>
    /// Runs a hard or soft refresh, or a retry of the failed games, of the selected profile and returns when it has ended or was refused. It runs on
    /// the thread pool, away from the page's context, and is not cancelled when the page goes away.
    /// </summary>
    public async Task StartAsync(RefreshMode mode)
    {
        if (mode is not (RefreshMode.Hard or RefreshMode.Soft or RefreshMode.Retry))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "A bulk refresh is hard, soft or a retry.");
        }

        var profileId = activeProfile.ProfileId;
        if (profileId is null)
        {
            Show(NoProfileMessage);
            return;
        }

        Show(null);
        try
        {
            var summary = await Task.Run(() => mode switch
            {
                RefreshMode.Hard => refresh.RunHardAsync(profileId, CancellationToken.None),
                RefreshMode.Soft => refresh.RunSoftAsync(profileId, CancellationToken.None),
                _ => refresh.RunRetryAsync(profileId, CancellationToken.None),
            });

            // A run that started reports its own result through the progress.
            if (!summary.Started)
            {
                Show(summary.Message);
            }
        }
        catch (Exception error)
        {
            LogError(logger, error);
            Show(ErrorMessage);
        }
    }

    public void Dispose()
    {
        _subscription?.Dispose();
        _subscription = null;

        // A message belongs to the visit it was shown on; the page may watch again.
        Message = null;
    }

    private void Show(string? message)
    {
        Message = message;
        Changed?.Invoke();
    }

    private void OnProgress(RefreshProgress state)
    {
        var ended = _state.IsRunning && !state.IsRunning;
        _state = state;
        if (ended)
        {
            Message = null;
        }

        Changed?.Invoke();
        if (ended)
        {
            Finished?.Invoke();
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A refresh started from the page failed")]
    private static partial void LogError(ILogger logger, Exception error);
}
