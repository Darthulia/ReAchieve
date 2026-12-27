namespace ReAchieve.Core.Detection;

/// <summary>
/// The fetched achievement data of one game cannot be compared (for example a duplicate or empty API name).
/// The caller treats the game as "unknown" for this refresh (SPEC D6). The message never contains an API name,
/// a profile id or a key.
/// </summary>
public sealed class InvalidAchievementDataException : Exception
{
    public InvalidAchievementDataException()
    {
    }

    public InvalidAchievementDataException(string message)
        : base(message)
    {
    }

    public InvalidAchievementDataException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
