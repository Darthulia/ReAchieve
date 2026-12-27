namespace ReAchieve.Core.Stores;

/// <summary>Where the copy went, or why there is none.</summary>
public sealed record BackupResult(string? FilePath, string? Error)
{
    public bool Succeeded => Error is null;
}

/// <summary>Copies the whole database to a new file in a folder the owner chooses (SPEC 5.7 page 8, R7).</summary>
public interface IDatabaseBackup
{
    string DefaultFolder { get; }

    /// <summary>
    /// Writes a consistent, timestamped copy. An existing file is never overwritten. Expected failures (folder,
    /// disk, database) are returned, not thrown.
    /// </summary>
    Task<BackupResult> BackUpAsync(string folder, CancellationToken cancellationToken = default);
}
