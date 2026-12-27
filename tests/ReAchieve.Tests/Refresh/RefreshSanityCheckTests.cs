using ReAchieve.Core.Refresh;
using Xunit;

namespace ReAchieve.Tests.Refresh;

public sealed class RefreshSanityCheckTests
{
    [Theory]
    [InlineData(1050, 2100, 50, false)]
    [InlineData(1049, 2100, 50, true)]
    [InlineData(2, 3, 67, true)]
    [InlineData(2, 3, 66, false)]
    [InlineData(0, 0, 50, false)]
    [InlineData(0, 0, 100, false)]
    [InlineData(0, 1, 0, false)]
    [InlineData(0, 1, 1, true)]
    [InlineData(99, 100, 100, true)]
    [InlineData(100, 100, 100, false)]
    public void AListIsSuspectOnlyBelowTheShareOfKnownGames(int found, int known, int threshold, bool suspect) =>
        Assert.Equal(suspect, RefreshSanityCheck.IsSuspect(found, known, threshold));
}
