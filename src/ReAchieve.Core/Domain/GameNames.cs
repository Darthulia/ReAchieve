namespace ReAchieve.Core.Domain;

/// <summary>
/// The order of game names everywhere. Steam sends some with surrounding whitespace, which is ignored.
/// </summary>
public static class GameNames
{
    public static IComparer<string> Order { get; } = Comparer<string>.Create(
        (a, b) => StringComparer.InvariantCultureIgnoreCase.Compare(a?.Trim(), b?.Trim()));
}
