namespace ReAchieve.Core.Detection;

/// <summary>
/// The compact text form of a snapshot's API-name set (<c>GameSnapshot.ApiNames</c>, SPEC 5.5).
/// Format: the distinct names, sorted ordinally (case-sensitive), joined by a single <c>\n</c>. The empty set is the
/// empty string. The form is canonical, so two equal sets always encode to the same text.
/// </summary>
public static class ApiNameSet
{
    private const char Separator = '\n';

    /// <summary>Encodes a set of API names. Duplicates are stored once and the input order does not matter.</summary>
    /// <exception cref="InvalidAchievementDataException">A name is empty, only white space, or contains a line break.</exception>
    public static string Encode(IEnumerable<string> apiNames)
    {
        ArgumentNullException.ThrowIfNull(apiNames);

        var set = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var name in apiNames)
        {
            if (!IsStorable(name))
            {
                throw new InvalidAchievementDataException(
                    "An achievement API name is empty or contains a line break, so it cannot be stored.");
            }

            set.Add(name);
        }

        return string.Join(Separator, set);
    }

    /// <summary>Decodes stored text into a set (ordinal). Accepts any order and repeated names.</summary>
    /// <exception cref="FormatException">The text has an empty entry or a carriage return, so it is corrupt.</exception>
    public static HashSet<string> Decode(string encoded)
    {
        ArgumentNullException.ThrowIfNull(encoded);

        var set = new HashSet<string>(StringComparer.Ordinal);
        if (encoded.Length == 0)
        {
            return set;
        }

        foreach (var name in encoded.Split(Separator))
        {
            if (!IsStorable(name))
            {
                throw new FormatException("The stored API-name set is corrupt (an empty entry or a carriage return).");
            }

            set.Add(name);
        }

        return set;
    }

    /// <summary>True when the name can be stored in this format: not null, not only white space, no line break.</summary>
    public static bool IsStorable(string? apiName) =>
        !string.IsNullOrWhiteSpace(apiName) && apiName.IndexOfAny(['\n', '\r']) < 0;
}
