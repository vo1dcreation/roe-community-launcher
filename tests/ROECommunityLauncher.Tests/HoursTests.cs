using System.Text.Json;
using ROECommunityLauncher.Services;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class HoursTests
{
    private const string Real = """
    {"hours":[{"coming":[{"from":1798048800,"until":1798066800},{"from":1798135200,"until":1798153200}],"days":["tue","wed","thu"],"from":"19:00","id":1,"maps":[],"mode":"normal","mode_title":"Normal","name":"EU FPP Squad MM","next":{"from":1798048800,"until":1798066800},"players":2,"players_auto":true,"queue":"squad-fpp","region":"eu","rotation":[{"map":"europa","map_title":"Europa","mode":"pirate","mode_title":"Grand Adventure","weight":1},{"map":"dione","map_title":"Dione","mode":"normal","mode_title":"Normal","weight":1},{"map":"europa","map_title":"Europa","mode":"pirate","mode_title":"Grand Adventure","weight":1},{"map":"vera","map_title":"Vera","mode":"normal","mode_title":"Normal","weight":1}],"rotation_order":"rotate","running":null,"sized":true,"to":"24:00","tz":"Europe/Berlin"}]}
    """;

    private static List<MatchHours> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return LeaderboardService.ParseHours(doc.RootElement);
    }

    private static DateTimeOffset At(long unix) => DateTimeOffset.FromUnixTimeSeconds(unix);

    [Fact]
    public void ParseHours_RealAnswer()
    {
        var h = Assert.Single(Parse(Real));
        Assert.Equal("Squad FPP", h.Queue);
        Assert.Equal("EU", h.Region);
        Assert.Equal("Normal", h.Mode);
        Assert.Equal(new[] { "Europa (Grand Adventure)", "Dione", "Vera" }, h.Maps);
        Assert.Equal(2, h.Players);
        Assert.True(h.PlayersAuto);
        Assert.Equal(2, h.Times.Count);
        Assert.Equal(At(1798048800), h.Times[0].From);
        Assert.Equal(At(1798153200), h.Times[1].Until);
    }

    [Fact]
    public void ParseHours_RunningEntry_IsMergedWithComing()
    {
        var h = Assert.Single(Parse("""
        {"hours":[{"queue":"duo-tpp","region":"eu","searching":5,"running":{"from":100,"until":200},
          "coming":[{"from":300,"until":400},{"from":100,"until":200},{"from":500,"until":500}]}]}
        """));
        Assert.Equal(5, h.Searching);
        Assert.Equal(new[] { (At(100), At(200)), (At(300), At(400)) }, h.Times);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"hours":null}""")]
    [InlineData("""{"hours":[]}""")]
    public void ParseHours_MissingOrEmpty_IsEmpty(string json) => Assert.Empty(Parse(json));

    [Fact]
    public void ParseHours_NotSized_RegionAll_MapsFallback()
    {
        var h = Assert.Single(Parse("""
        {"hours":[{"queue":"squad-fpp","sized":false,"region":"all","rotation":[],"rotation_order":"maps","maps":["Europa","Vera","Europa"],
          "coming":[{"from":100,"until":200}]}]}
        """));
        Assert.Equal("", h.Queue);
        Assert.Equal("", h.Region);
        Assert.Equal(new[] { "Europa", "Vera" }, h.Maps);
    }

    [Fact]
    public void ParseHours_BrokenEntry_IsSkipped()
    {
        var list = Parse("""
        {"hours":[
          {"region":"eu","coming":[{"from":100,"until":200}]},
          "broken",
          {"region":"xx","coming":[{"from":"soon","until":200}]},
          {"region":"na","coming":[{"from":100,"until":200}]}
        ]}
        """);
        Assert.Equal(new[] { "EU", "NA" }, list.Select(h => h.Region));
    }

    [Fact]
    public void CurrentAndNext_AtTheBorders()
    {
        var h = Assert.Single(Parse(Real));
        var second = At(1798135200);

        Assert.Null(h.Current(At(1798048799)));
        Assert.Equal(At(1798048800), h.Next(At(1798048799))!.Value.From);

        Assert.Equal(At(1798048800), h.Current(At(1798048800))!.Value.From);
        Assert.Equal(second, h.Next(At(1798048800))!.Value.From);

        Assert.NotNull(h.Current(At(1798066799)));
        Assert.Null(h.Current(At(1798066800)));
        Assert.Equal(second, h.Next(At(1798066800))!.Value.From);

        Assert.Null(h.Current(At(1798153200)));
        Assert.Null(h.Next(At(1798153200)));
    }
}
