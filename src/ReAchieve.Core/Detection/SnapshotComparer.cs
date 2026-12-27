using ReAchieve.Core.Completion;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Steam;

namespace ReAchieve.Core.Detection;

/// <summary>
/// Compares one successfully fetched game with what is stored about it (SPEC D5, 5.5, R4). Pure logic: no I/O.
/// Achievements are matched by API name only (ordinal, case-sensitive), never by position or display name, so a
/// rename is reported as one removed plus one added name.
/// </summary>
public static class SnapshotComparer
{
    /// <summary>
    /// Compares the fetch with the last snapshot (which names existed, and the counts) and the stored achievements
    /// (which of them were unlocked; a snapshot does not record that).
    /// </summary>
    /// <param name="lastSnapshot">The newest snapshot, or null when the game has none (the fetch is the baseline).</param>
    /// <param name="storedAchievements">
    /// The game's current-state achievements before this fetch. Only used for newly unlocked and newly locked names;
    /// a name missing here has an unknown previous state and is reported as neither.
    /// </param>
    /// <param name="fetched">
    /// Every achievement the game has now. An empty list means the game has none (a "no achievements" result).
    /// If the last snapshot had achievements, an empty list gives an <see cref="SnapshotDiff.IsUnknown"/> diff.
    /// </param>
    /// <exception cref="InvalidAchievementDataException">
    /// The fetch has a duplicate API name, or a name that is empty or has a line break, or the last snapshot's
    /// stored name set is corrupt. The caller treats the game as "unknown" for this refresh (D6).
    /// </exception>
    public static SnapshotDiff Compare(
        GameSnapshot? lastSnapshot,
        IEnumerable<GameAchievement> storedAchievements,
        IReadOnlyList<PlayerAchievement> fetched)
    {
        ArgumentNullException.ThrowIfNull(storedAchievements);
        ArgumentNullException.ThrowIfNull(fetched);

        var current = ReadFetched(fetched);
        var total = current.Count;
        var unlocked = current.Count(pair => pair.Value);
        var completed = CompletionRule.IsCompleted(unlocked, total);
        var apiNames = ApiNameSet.Encode(current.Keys);

        if (lastSnapshot is null)
        {
            return new SnapshotDiff
            {
                IsBaseline = true,
                Added = [],
                Removed = [],
                NewlyUnlocked = [],
                NewlyLocked = [],
                Total = total,
                Unlocked = unlocked,
                Completed = completed,
                ApiNames = apiNames,
                SnapshotRequired = true,
            };
        }

        HashSet<string> previousNames;
        try
        {
            previousNames = ApiNameSet.Decode(lastSnapshot.ApiNames);
        }
        catch (FormatException ex)
        {
            throw new InvalidAchievementDataException("The stored API-name set of the last snapshot is corrupt.", ex);
        }

        if (total == 0 && previousNames.Count > 0)
        {
            // Had achievements, now none: not trusted (D6, M2-19). Keep the last snapshot's state and report nothing.
            return new SnapshotDiff
            {
                IsBaseline = false,
                IsUnknown = true,
                Added = [],
                Removed = [],
                NewlyUnlocked = [],
                NewlyLocked = [],
                Total = lastSnapshot.Total,
                Unlocked = lastSnapshot.Unlocked,
                Completed = lastSnapshot.Completed,
                ApiNames = lastSnapshot.ApiNames,
                SnapshotRequired = false,
            };
        }

        var added = Sorted(current.Keys.Where(name => !previousNames.Contains(name)));
        var removed = Sorted(previousNames.Where(name => !current.ContainsKey(name)));

        var wasUnlocked = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var achievement in storedAchievements)
        {
            wasUnlocked[achievement.ApiName] = achievement.Unlocked;
        }

        var kept = current.Where(pair => previousNames.Contains(pair.Key) && wasUnlocked.ContainsKey(pair.Key)).ToList();
        var newlyUnlocked = Sorted(kept.Where(pair => pair.Value && !wasUnlocked[pair.Key]).Select(pair => pair.Key));
        var newlyLocked = Sorted(kept.Where(pair => !pair.Value && wasUnlocked[pair.Key]).Select(pair => pair.Key));

        var snapshotRequired = total != lastSnapshot.Total
            || unlocked != lastSnapshot.Unlocked
            || added.Length > 0
            || removed.Length > 0;

        return new SnapshotDiff
        {
            IsBaseline = false,
            Added = added,
            Removed = removed,
            NewlyUnlocked = newlyUnlocked,
            NewlyLocked = newlyLocked,
            Total = total,
            Unlocked = unlocked,
            Completed = completed,
            ApiNames = apiNames,
            SnapshotRequired = snapshotRequired,
        };
    }

    private static Dictionary<string, bool> ReadFetched(IReadOnlyList<PlayerAchievement> fetched)
    {
        var current = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var achievement in fetched)
        {
            if (!ApiNameSet.IsStorable(achievement.ApiName))
            {
                throw new InvalidAchievementDataException(
                    "The fetched achievements contain an API name that is empty or has a line break.");
            }

            if (!current.TryAdd(achievement.ApiName, achievement.Unlocked))
            {
                throw new InvalidAchievementDataException("The fetched achievements contain a duplicate API name.");
            }
        }

        return current;
    }

    private static string[] Sorted(IEnumerable<string> names) => [.. names.Order(StringComparer.Ordinal)];
}
