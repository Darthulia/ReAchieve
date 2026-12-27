using ReAchieve.RealAccountCheck;
using Xunit;

namespace ReAchieve.Tests.RealAccountCheck;

public class CheckOptionsTests
{
    [Fact]
    public void Defaults_are_the_application_defaults_with_a_small_burst()
    {
        var result = CheckOptions.Parse(["--normal", "10"]);

        Assert.Null(result.Error);
        var o = result.Options!;
        Assert.Equal(4, o.Concurrency);
        Assert.Equal(250, o.SpacingMs);
        Assert.Equal(3, o.Attempts);
        Assert.Equal(20, o.Burst);
        Assert.Equal([new AppTarget("normal", 10)], o.Targets);
    }

    [Fact]
    public void Roles_and_repeated_extras_are_parsed_in_order()
    {
        var o = CheckOptions.Parse(["--hidden", "1", "--none", "2", "--normal", "3", "--extra", "4", "--extra", "5"]).Options!;

        Assert.Equal(
            [new AppTarget("hidden", 1), new AppTarget("none", 2), new AppTarget("normal", 3), new AppTarget("extra-1", 4), new AppTarget("extra-2", 5)],
            o.Targets);
    }

    [Fact]
    public void Settings_are_taken_from_arguments_and_bounded()
    {
        var o = CheckOptions.Parse(["--normal", "3", "--burst", "50", "--concurrency", "8", "--spacing-ms", "0", "--attempts", "1"]).Options!;

        Assert.Equal((50, 8, 0, 1), (o.Burst, o.Concurrency, o.SpacingMs, o.Attempts));
    }

    [Theory]
    [InlineData("--burst", "101")]
    [InlineData("--burst", "-1")]
    [InlineData("--concurrency", "0")]
    [InlineData("--concurrency", "17")]
    [InlineData("--spacing-ms", "5001")]
    [InlineData("--attempts", "0")]
    [InlineData("--attempts", "6")]
    [InlineData("--normal", "0")]
    [InlineData("--normal", "abc")]
    public void Out_of_range_values_are_rejected(string name, string value)
    {
        var args = name == "--normal" ? new[] { name, value } : new[] { "--normal", "3", name, value };

        var result = CheckOptions.Parse(args);

        Assert.Null(result.Options);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void Missing_apps_and_unknown_arguments_are_rejected_without_echoing_the_value()
    {
        var secretLooking = new string('f', 32);

        var none = CheckOptions.Parse([]);
        var unknown = CheckOptions.Parse(["--normal", "3", secretLooking]);
        var badValue = CheckOptions.Parse(["--normal", secretLooking]);

        Assert.NotNull(none.Error);
        Assert.NotNull(unknown.Error);
        Assert.NotNull(badValue.Error);
        Assert.DoesNotContain(secretLooking, unknown.Error);
        Assert.DoesNotContain(secretLooking, badValue.Error);
    }

    [Fact]
    public void Burst_target_prefers_normal_then_hidden_then_extra_then_the_first_target()
    {
        Assert.Equal(3, CheckOptions.Parse(["--none", "2", "--normal", "3", "--hidden", "1"]).Options!.BurstTarget!.AppId);
        Assert.Equal(1, CheckOptions.Parse(["--none", "2", "--hidden", "1"]).Options!.BurstTarget!.AppId);
        Assert.Equal(4, CheckOptions.Parse(["--none", "2", "--extra", "4"]).Options!.BurstTarget!.AppId);
        Assert.Null(CheckOptions.Parse(["--none", "2"]).Options!.BurstTarget);
    }
}
