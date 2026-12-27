namespace ReAchieve.Core.Configuration;

/// <summary>Outcome of resolving one secret value.</summary>
public enum SecretStatus
{
    /// <summary>No source supplied a value (absent or an empty placeholder).</summary>
    NotSet,

    /// <summary>A source supplied a value, but it fails the format check.</summary>
    Invalid,

    /// <summary>A source supplied a well-formed value.</summary>
    Valid,
}
