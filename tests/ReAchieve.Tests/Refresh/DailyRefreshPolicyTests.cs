using ReAchieve.Core.Refresh;
using ReAchieve.Core.Settings;
using Xunit;

namespace ReAchieve.Tests.Refresh;

/// <summary>When the daily refresh is due (#26, SPEC 5.3, D12), with a fake clock and time zone.</summary>
public sealed class DailyRefreshPolicyTests
{
    private static readonly TimeZoneInfo PlusTwo =
        TimeZoneInfo.CreateCustomTimeZone("test+2", TimeSpan.FromHours(2), "test+2", "test+2");

    private readonly FakeClock _clock = new() { Zone = PlusTwo };

    private bool IsDue(DateTime? lastSuccess = null, DateTime? lastFailure = null, AppSettings? settings = null) =>
        new DailyRefreshPolicy(_clock).IsDue(settings ?? new AppSettings(), lastSuccess, lastFailure);

    private static DateTime Utc(int month, int day, int hour, int minute = 0) =>
        new(2026, month, day, hour, minute, 0, DateTimeKind.Utc);

    private void At(DateTime utc) => _clock.Now = new DateTimeOffset(utc);

    [Fact]
    public void ItIsDueWhenThereHasNeverBeenASuccessfulHardRefresh()
    {
        At(Utc(5, 10, 9));

        Assert.True(IsDue());
    }

    [Fact]
    public void ItIsNotDueWhenOneSucceededEarlierTheSameLocalDay()
    {
        At(Utc(5, 10, 20));

        Assert.False(IsDue(lastSuccess: Utc(5, 10, 1)));
    }

    [Fact]
    public void ANewDayStartsAtLocalMidnightNotAtUtcMidnight()
    {
        var success = Utc(5, 10, 12);

        At(Utc(5, 10, 21, 59)); // 23:59 local
        Assert.False(IsDue(success));

        At(Utc(5, 10, 22)); // 00:00 local on the 11th
        Assert.True(IsDue(success));
    }

    [Fact]
    public void ASuccessJustAfterLocalMidnightCountsForTheNewDayThoughUtcIsStillOnTheOldOne()
    {
        At(Utc(5, 10, 23)); // 01:00 local on the 11th

        Assert.False(IsDue(lastSuccess: Utc(5, 10, 22, 5)));
    }

    [Theory]
    [InlineData(5, 59, false)]
    [InlineData(6, 0, true)]
    [InlineData(21, 30, true)]
    public void ItWaitsForTheEarliestLocalTime(int localHour, int minute, bool due)
    {
        At(Utc(5, 10, localHour - 2, minute));

        Assert.Equal(due, IsDue(Utc(5, 9, 12), settings: new AppSettings { DailyEarliestTime = new TimeOnly(6, 0) }));
    }

    [Fact]
    public void ItIsNeverDueWhenTheDailyRefreshIsOff()
    {
        At(Utc(5, 10, 9));

        Assert.False(IsDue(settings: new AppSettings { DailyRefreshEnabled = false }));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(59, false)]
    [InlineData(60, true)]
    public void AFailureIsFollowedByAOneHourCoolDown(int minutesLater, bool due)
    {
        At(Utc(5, 10, 9).AddMinutes(minutesLater));

        Assert.Equal(due, IsDue(lastFailure: Utc(5, 10, 9)));
    }

    [Fact]
    public void TheCoolDownCarriesOverMidnight()
    {
        At(Utc(5, 10, 22, 10)); // 00:10 local

        Assert.False(IsDue(lastSuccess: Utc(5, 9, 9), lastFailure: Utc(5, 10, 21, 50)));
    }

    [Fact]
    public void AFailureTimeInTheFutureDoesNotBlock()
    {
        // The clock was set back: waiting until it catches up could take for ever.
        At(Utc(5, 10, 9));

        Assert.True(IsDue(lastFailure: Utc(5, 12, 9)));
    }

    [Fact]
    public void OnTheDayTheClocksGoForwardASkippedEarliestTimeCountsAsPassed()
    {
        _clock.Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
        var settings = new AppSettings { DailyEarliestTime = new TimeOnly(2, 30) };

        // 29 March 2026: 02:00 local jumps to 03:00 at 01:00 UTC.
        At(Utc(3, 29, 0, 59));
        Assert.False(IsDue(Utc(3, 28, 12), settings: settings));

        At(Utc(3, 29, 1));
        Assert.True(IsDue(Utc(3, 28, 12), settings: settings));
    }

    [Fact]
    public void OnTheDayTheClocksGoBackTheRepeatedHourDoesNotRunItTwice()
    {
        _clock.Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
        var settings = new AppSettings { DailyEarliestTime = new TimeOnly(2, 30) };

        // 25 October 2026: 03:00 local goes back to 02:00 at 01:00 UTC, so 02:30 happens twice.
        At(Utc(10, 25, 0, 30));
        Assert.True(IsDue(Utc(10, 24, 12), settings: settings));

        At(Utc(10, 25, 1, 30));
        Assert.False(IsDue(Utc(10, 25, 0, 31), settings: settings));

        // The day is 25 hours long; the next one starts at 23:00 UTC.
        At(Utc(10, 25, 22, 59));
        Assert.False(IsDue(Utc(10, 25, 0, 31)));
        At(Utc(10, 25, 23));
        Assert.True(IsDue(Utc(10, 25, 0, 31)));
    }
}
