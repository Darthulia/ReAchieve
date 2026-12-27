using System.ComponentModel.DataAnnotations;
using ReAchieve.Core.Validation;
using Xunit;

namespace ReAchieve.Tests.Validation;

public class SteamValidationAttributeTests
{
    private sealed class IdModel
    {
        [SteamId64]
        public string? Value { get; set; }
    }

    private sealed class KeyModel
    {
        [SteamApiKey]
        public string? Value { get; set; }
    }

    private sealed class IntModel
    {
        [SteamId64]
        public int Value { get; set; }
    }

    private static string Id(int digitCount = 10, char digit = '0') => "7656119" + new string(digit, digitCount);

    private static string Key(int length = 32, char c = 'a') => new string(c, length);

    private static List<ValidationResult> Validate(object model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results;
    }

    public static TheoryData<string> ValidIds() => new()
    {
        Id(),
        Id(10, '9'),
        Id(10, '5'),
    };

    public static TheoryData<string> InvalidIds() => new()
    {
        Id(9),                          // too short (16 digits)
        Id(11),                         // too long (18 digits)
        "7656118" + new string('0', 10), // wrong prefix
        "1" + new string('0', 16),      // wrong prefix
        "7656119" + new string('0', 9) + "x", // non-digit
        "7656119" + new string('0', 9) + "\u0663", // non-ASCII digit
        " " + Id(),                     // leading whitespace
        Id() + " ",                     // trailing whitespace
        Id() + "\n",                    // trailing newline
        new string(' ', 3),             // whitespace only
    };

    public static TheoryData<string> ValidKeys() => new()
    {
        Key(),
        Key(32, '0'),
        Key(16, 'a') + Key(16, 'F'),   // mixed case
        Key(32, 'F'),                  // uppercase
        Key(16, '9') + Key(16, 'c'),
    };

    public static TheoryData<string> InvalidKeys() => new()
    {
        Key(31),                       // too short
        Key(33),                       // too long
        Key(31) + "g",                 // non-hex
        Key(31) + "-",                 // non-hex symbol
        Key(31) + "\u0663",            // non-ASCII digit
        " " + Key(),                   // leading whitespace
        Key() + " ",                   // trailing whitespace
        Key() + "\n",                  // trailing newline
        Key(16) + " " + Key(15),       // inner whitespace
        new string(' ', 32),           // whitespace only
    };

    [Theory]
    [MemberData(nameof(ValidIds))]
    public void SteamId64_accepts_valid_values(string value)
    {
        Assert.Empty(Validate(new IdModel { Value = value }));
    }

    [Theory]
    [MemberData(nameof(InvalidIds))]
    public void SteamId64_rejects_invalid_values(string value)
    {
        Assert.Single(Validate(new IdModel { Value = value }));
    }

    [Theory]
    [MemberData(nameof(ValidKeys))]
    public void SteamApiKey_accepts_valid_values(string value)
    {
        Assert.Empty(Validate(new KeyModel { Value = value }));
    }

    [Theory]
    [MemberData(nameof(InvalidKeys))]
    public void SteamApiKey_rejects_invalid_values(string value)
    {
        Assert.Single(Validate(new KeyModel { Value = value }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Null_and_empty_are_left_to_Required(string? value)
    {
        Assert.Empty(Validate(new IdModel { Value = value }));
        Assert.Empty(Validate(new KeyModel { Value = value }));
    }

    [Fact]
    public void SteamId64_rejects_non_string_values()
    {
        Assert.Single(Validate(new IntModel { Value = 123 }));
    }

    [Fact]
    public void Error_messages_never_echo_the_submitted_value()
    {
        var badId = "7656118" + new string('7', 10);
        var badKey = new string('z', 32);

        var idMessage = Assert.Single(Validate(new IdModel { Value = badId })).ErrorMessage;
        var keyMessage = Assert.Single(Validate(new KeyModel { Value = badKey })).ErrorMessage;

        Assert.NotNull(idMessage);
        Assert.NotNull(keyMessage);
        Assert.DoesNotContain(badId, idMessage);
        Assert.DoesNotContain(badKey, keyMessage);
        Assert.DoesNotContain("zzz", keyMessage);
    }

    [Fact]
    public void Error_messages_name_the_member_not_the_value()
    {
        var result = Assert.Single(Validate(new KeyModel { Value = "bad" }));

        Assert.Contains(nameof(KeyModel.Value), result.MemberNames);
        Assert.DoesNotContain("bad", result.ErrorMessage);
    }
}
