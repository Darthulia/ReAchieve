using System.ComponentModel.DataAnnotations;

namespace ReAchieve.Core.Validation;

/// <summary>
/// Format check for a Steam Web API key: exactly 32 ASCII hexadecimal characters, case-insensitive.
/// Null and empty are accepted; combine with <c>[Required]</c> to reject them.
/// The error message never contains the submitted value.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class SteamApiKeyAttribute : ValidationAttribute
{
    private const int Length = 32;

    public SteamApiKeyAttribute()
        : base("The {0} field must be a Steam API key (32 hexadecimal characters).")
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
        if (text.Length != Length)
        {
            return false;
        }

        foreach (var c in text)
        {
            if (!(c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F'))
            {
                return false;
            }
        }

        return true;
    }
}
