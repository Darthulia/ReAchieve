namespace ReAchieve.Core.Domain;

/// <summary>
/// A stored state of one game, written only when totals or the API-name set change (SPEC 5.5, D7).
/// Never auto-deleted.
/// </summary>
public class GameSnapshot : IProfileOwned
{
    public long Id { get; set; }

    public string ProfileId { get; set; } = string.Empty;

    public int AppId { get; set; }

    /// <summary>When the snapshot was taken (UTC).</summary>
    public DateTime TakenAt { get; set; }

    public int Total { get; set; }

    public int Unlocked { get; set; }

    public bool Completed { get; set; }

    /// <summary>The compact serialized set of achievement API names. The format belongs to the snapshot logic.</summary>
    public string ApiNames { get; set; } = string.Empty;
}
