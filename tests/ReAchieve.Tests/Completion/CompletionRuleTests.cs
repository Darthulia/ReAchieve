using System.Globalization;
using ReAchieve.Core.Completion;
using Xunit;

namespace ReAchieve.Tests.Completion;

public class CompletionRuleTests
{
    public static TheoryData<int, int, decimal> PercentCases() => new()
    {
        { 0, 10, 0.0m },
        { 0, 1, 0.0m },
        { 1, 1000000, 0.0m },       // 0.0001% rounds down to 0.0
        { 1, 10, 10.0m },
        { 1, 3, 33.3m },            // 33.33...
        { 2, 3, 66.6m },            // 66.66...
        { 1, 4, 25.0m },
        { 999, 1000, 99.9m },       // 99.9 exactly
        { 1999, 2000, 99.9m },      // 99.95 rounds down to 99.9, never 100.0
        { 9999, 10000, 99.9m },     // 99.99
        { 1, 1000, 0.1m },          // exactly 0.1
        { 1, 2, 50.0m },
        { 1, 1, 100.0m },
        { 3, 3, 100.0m },
        { 1000, 1000, 100.0m },
    };

    [Theory]
    [MemberData(nameof(PercentCases))]
    public void Percent_is_unlocked_over_total_rounded_down_to_one_decimal(int unlocked, int total, decimal expected)
    {
        Assert.Equal(expected, CompletionRule.Percent(unlocked, total));
    }

    [Theory]
    [InlineData(0, 10, "0.0")]
    [InlineData(1, 3, "33.3")]
    [InlineData(999, 1000, "99.9")]
    [InlineData(1999, 2000, "99.9")]
    [InlineData(1000, 1000, "100.0")]
    public void Percent_formats_with_exactly_one_decimal(int unlocked, int total, string expected)
    {
        var percent = CompletionRule.Percent(unlocked, total);

        Assert.NotNull(percent);
        Assert.Equal(expected, percent.Value.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Percent_is_never_100_unless_every_achievement_is_unlocked()
    {
        const int total = int.MaxValue;

        Assert.Equal(99.9m, CompletionRule.Percent(total - 1, total));
        Assert.Equal(100.0m, CompletionRule.Percent(total, total));
    }

    public static TheoryData<int, int, decimal> LargeNumberCases() => new()
    {
        { 0, int.MaxValue, 0.0m },
        { 1, int.MaxValue, 0.0m },
        { int.MaxValue / 2, int.MaxValue, 49.9m },
        { int.MaxValue - 1, int.MaxValue, 99.9m },
        { int.MaxValue, int.MaxValue, 100.0m },
    };

    [Theory]
    [MemberData(nameof(LargeNumberCases))]
    public void Percent_handles_large_numbers_without_overflow(int unlocked, int total, decimal expected)
    {
        Assert.Equal(expected, CompletionRule.Percent(unlocked, total));
    }

    [Fact]
    public void Percent_is_null_when_the_game_has_no_achievements()
    {
        Assert.Null(CompletionRule.Percent(0, 0));
    }

    [Theory]
    [InlineData(-1, 10)]
    [InlineData(0, -1)]
    [InlineData(11, 10)]
    [InlineData(1, 0)]
    public void Percent_rejects_impossible_counts(int unlocked, int total)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CompletionRule.Percent(unlocked, total));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 3)]
    [InlineData(1000, 1000)]
    [InlineData(int.MaxValue, int.MaxValue)]
    public void A_game_is_completed_when_every_achievement_is_unlocked(int unlocked, int total)
    {
        Assert.True(CompletionRule.IsCompleted(unlocked, total));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 10)]
    [InlineData(1, 3)]
    [InlineData(999, 1000)]
    [InlineData(1999, 2000)]
    [InlineData(int.MaxValue - 1, int.MaxValue)]
    public void A_game_is_not_completed_when_an_achievement_is_missing(int unlocked, int total)
    {
        Assert.False(CompletionRule.IsCompleted(unlocked, total));
    }

    [Fact]
    public void A_game_without_achievements_is_not_completed()
    {
        Assert.False(CompletionRule.IsCompleted(0, 0));
    }

    [Theory]
    [InlineData(-1, 10)]
    [InlineData(11, 10)]
    public void IsCompleted_rejects_impossible_counts(int unlocked, int total)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CompletionRule.IsCompleted(unlocked, total));
    }
}
