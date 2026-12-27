using ReAchieve.Core.Detection;
using Xunit;

namespace ReAchieve.Tests.Detection;

public class ApiNameSetTests
{
    [Fact]
    public void Empty_set_encodes_to_an_empty_string_and_back()
    {
        Assert.Equal(string.Empty, ApiNameSet.Encode([]));
        Assert.Empty(ApiNameSet.Decode(string.Empty));
    }

    [Fact]
    public void Names_are_sorted_ordinally_and_joined_by_a_newline()
    {
        Assert.Equal("ACH_A\nACH_B\nach_a", ApiNameSet.Encode(["ach_a", "ACH_B", "ACH_A"]));
    }

    [Fact]
    public void Encoding_does_not_depend_on_input_order()
    {
        Assert.Equal(ApiNameSet.Encode(["FAKE_1", "FAKE_2", "FAKE_3"]), ApiNameSet.Encode(["FAKE_3", "FAKE_1", "FAKE_2"]));
    }

    [Fact]
    public void Duplicates_are_stored_once()
    {
        Assert.Equal("FAKE_1\nFAKE_2", ApiNameSet.Encode(["FAKE_2", "FAKE_1", "FAKE_2"]));
    }

    [Fact]
    public void Names_differing_only_in_case_are_different_names()
    {
        var decoded = ApiNameSet.Decode(ApiNameSet.Encode(["Fake", "FAKE"]));

        Assert.Equal(2, decoded.Count);
    }

    public static TheoryData<string[]> RoundTripCases() => new()
    {
        Array.Empty<string>(),
        new[] { "ONLY" },
        new[] { "B", "A", "C" },
        new[] { "X", "X", "Y" },
        new[] { "with space", "dots.and-dashes", "UNICODE_åäö" },
    };

    [Theory]
    [MemberData(nameof(RoundTripCases))]
    public void Round_trip_returns_the_same_set(string[] names)
    {
        var decoded = ApiNameSet.Decode(ApiNameSet.Encode(names));

        Assert.True(decoded.SetEquals(names));
        Assert.Equal(names.Distinct(StringComparer.Ordinal).Count(), decoded.Count);
    }

    [Fact]
    public void Encoding_is_stable_after_a_round_trip()
    {
        var encoded = ApiNameSet.Encode(["B", "A", "B"]);

        Assert.Equal(encoded, ApiNameSet.Encode(ApiNameSet.Decode(encoded)));
    }

    [Fact]
    public void Decode_accepts_unsorted_and_duplicated_text()
    {
        var decoded = ApiNameSet.Decode("B\nA\nB");

        Assert.True(decoded.SetEquals(["A", "B"]));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("HAS\nNEWLINE")]
    [InlineData("HAS\rRETURN")]
    public void Encode_rejects_names_that_cannot_be_stored(string bad)
    {
        Assert.Throws<InvalidAchievementDataException>(() => ApiNameSet.Encode(["GOOD", bad]));
    }

    [Theory]
    [InlineData("A\n\nB")]
    [InlineData("\n")]
    [InlineData("A\n")]
    [InlineData("A\r\nB")]
    public void Decode_rejects_corrupt_text(string corrupt)
    {
        Assert.Throws<FormatException>(() => ApiNameSet.Decode(corrupt));
    }
}
