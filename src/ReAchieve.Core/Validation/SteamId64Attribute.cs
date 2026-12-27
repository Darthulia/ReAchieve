using System.ComponentModel.DataAnnotations;

namespace ReAchieve.Core.Validation;

/// <summary>
/// Format check for a SteamID64: exactly 17 ASCII digits starting with <c>7656119</c>.
/// Null and empty are accepted; combine with <c>[Required]</c> to reject them.
/// The error message never contains the submitted value.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class SteamId64Attribute : ValidationAttribute
{
    private const string Prefix = "7656119";
    private const int Length = 17;

    public SteamId64Attribute()
        : base("The {0} field must be a SteamID64 (17 digits starting with 7656119).")
    {
    }

    public override bool IsValid(object? value)
    {
        if (value is null)
        {
            return true;
        }

        if (value is not string text)
        {
            return false;
        }

        return text.Length == 0 || IsValidFormat(text);
    }

    private static bool IsValidFormat(string text)
    {
        if (text.Length != Length || !text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var c in text)
        {
            if (c is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }
}
