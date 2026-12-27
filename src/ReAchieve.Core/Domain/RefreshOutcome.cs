namespace ReAchieve.Core.Domain;

/// <summary>How a refresh ended (SPEC 5.3, 5.4). Stored by name.</summary>
public enum RefreshOutcome
{
    Running,
    Succeeded,
    Aborted,
    Failed,

    /// <summary>Stopped by the caller, for example when the app closed. Not a failure.</summary>
    Cancelled,
}
