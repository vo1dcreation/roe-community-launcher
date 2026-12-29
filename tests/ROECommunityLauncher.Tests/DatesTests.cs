using ROECommunityLauncher.Services;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class DatesTests
{
    private static readonly DateTime Sep = new(2026, 9, 29, 19, 5, 3);   // Dienstag

    [Theory]
    [InlineData("en", "29 Sep 2026")]
    [InlineData("de", "29.09.2026")]
    [InlineData("ru", "29.09.2026")]
    [InlineData("zh", "2026/09/29")]
    public void Day_FollowsLanguage(string lang, string expected) => Assert.Equal(expected, Dates.Day(Sep, lang));

    [Theory]
    [InlineData("en", "Tue, 29 Sep")]
    [InlineData("de", "Di., 29.09.")]
    [InlineData("ru", "вт, 29.09")]
    [InlineData("zh", "周二 09/29")]
    public void DayShort_HasNoYear(string lang, string expected) => Assert.Equal(expected, Dates.DayShort(Sep, lang));

    [Fact]
    public void Arabic_KeepsDayMonthYearOrder()
    {
        Assert.Matches(@"^29\D+0?9\D+2026$", Dates.Day(Sep, "ar"));
        Assert.Matches(@"29\D+0?9$", Dates.DayShort(Sep, "ar"));
        Assert.DoesNotContain("2026", Dates.DayShort(Sep, "ar"));
    }

    [Fact]
    public void Weekday_HasYear()
    {
        Assert.Equal("Tue, 29 Sep 2026", Dates.Weekday(Sep, "en"));
        Assert.Equal("Di., 29.09.2026", Dates.Weekday(Sep, "de"));
    }

    [Fact]
    public void Time_Is24Hours()
    {
        Assert.Equal("19:05", Dates.Time(Sep));
        Assert.Equal("19:05:03", Dates.TimeSeconds(Sep));
        Assert.Equal("29 Sep 2026 19:05", Dates.Stamp(Sep, "en"));
    }
}
