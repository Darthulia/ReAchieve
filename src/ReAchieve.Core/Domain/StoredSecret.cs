namespace ReAchieve.Core.Domain;

/// <summary>A secret entered in the UI, encrypted (SPEC 5.1). Global, not profile-owned.</summary>
public sealed class StoredSecret
{
    public required string Name { get; set; }

    /// <summary>The Data Protection payload. Never the plaintext.</summary>
    public required string ProtectedValue { get; set; }
}
