namespace ReAchieve.Infrastructure.Persistence;

/// <summary>
/// A write would put or change profile-owned data outside the profile of the data scope. Nothing is saved.
/// The message names the entity type, never a profile id.
/// </summary>
public sealed class ProfileIsolationException : InvalidOperationException
{
    public ProfileIsolationException(string message)
        : base(message)
    {
    }

    public ProfileIsolationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
