namespace ReAchieve.Core.Configuration;

/// <summary>
/// Result of resolving a secret. <see cref="Value"/> is non-null only when <see cref="Status"/> is
/// <see cref="SecretStatus.Valid"/>. <see cref="Source"/> is the name of the source that supplied the value
/// (never the value itself). <see cref="ToString"/> never includes the value.
/// </summary>
public sealed class SecretResolution
{
    private SecretResolution(SecretStatus status, string? value, string? source)
    {
        Status = status;
        Value = value;
        Source = source;
    }

    public SecretStatus Status { get; }

    public string? Value { get; }

    public string? Source { get; }

    public static SecretResolution NotSet { get; } = new(SecretStatus.NotSet, null, null);

    public static SecretResolution Invalid(string source) => new(SecretStatus.Invalid, null, source);

    public static SecretResolution Valid(string value, string source) => new(SecretStatus.Valid, value, source);

    public override string ToString() => Source is null ? Status.ToString() : $"{Status} (from {Source})";
}
