namespace ReAchieve.Core.Domain;

/// <summary>Refresh modes (SPEC 5.3). Stored by name.</summary>
public enum RefreshMode
{
    Hard,
    Soft,
    PerGame,

    /// <summary>The games that failed earlier, again (SPEC 5.3).</summary>
    Retry,
}
