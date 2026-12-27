namespace ReAchieve.Core.Refresh;

/// <summary>
/// The answer to a request to start a refresh: either a lease to dispose when the work ends (however it ends), or a
/// message that says why it was refused. A refused request is not queued.
/// </summary>
public sealed class RefreshStart
{
    private RefreshStart(IDisposable? lease, string? refusalMessage)
    {
        Lease = lease;
        RefusalMessage = refusalMessage;
    }

    public bool Started => Lease is not null;

    public IDisposable? Lease { get; }

    public string? RefusalMessage { get; }

    internal static RefreshStart Accepted(IDisposable lease) => new(lease, null);

    internal static RefreshStart Refused(string message) => new(null, message);
}
