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

    private const string Live = """
    {"hours":[
      {"queue":"squad-fpp","region":"eu","sized":true,"small":{"size":"duo","below":14},"views":null,"view_change":null,
       "rotation":[{"map":"europa","map_title":"Europa","mode":"pirate","mode_title":"Grand Adventure"},{"map":"dione","map_title":"Dione","mode":"normal"},{"map":"europa","map_title":"Europa","mode":"pirate","mode_title":"Grand Adventure"},{"map":"vera","map_title":"Vera","mode":"normal"}],
       "coming":[{"from":1798653600,"until":1798668000}]},
      {"queue":"squad-tpp","region":"eu","sized":true,"small":{"size":"duo","below":14},"views":null,"view_change":null,
       "rotation":[{"map":"europa","map_title":"Europa","mode":"pirate","mode_title":"Grand Adventure"},{"map":"dione","map_title":"Dione","mode":"normal"},{"map":"europa","map_title":"Europa","mode":"pirate","mode_title":"Grand Adventure"},{"map":"vera","map_title":"Vera","mode":"normal"}],
       "coming":[{"from":1798567200,"until":1798581600}]},
      {"queue":"squad-fpp","region":"eu","sized":true,"small":{"size":"duo","below":14},
       "views":[{"queue":"squad-fpp","minutes":90},{"queue":"squad-tpp","minutes":60}],"view_change":null,
       "rotation":[{"map":"europa","map_title":"Europa","mode":"pirate","mode_title":"Grand Adventure"},{"map":"dione","map_title":"Dione","mode":"normal"},{"map":"europa","map_title":"Europa","mode":"pirate","mode_title":"Grand Adventure"},{"map":"vera","map_title":"Vera","mode":"normal"}],
       "coming":[{"from":1798135200,"until":1798149600}]}
    ]}
    """;

    [Fact]
    public void ParseHours_LiveAnswer_ThreeEntries()
    {
        var list = Parse(Live);
        Assert.Equal(new[] { "Squad FPP", "Squad TPP", "Squad FPP" }, list.Select(h => h.Queue));
        Assert.Equal(new[] { At(1798653600), At(1798567200), At(1798135200) }, list.Select(h => h.Times[0].From));
        Assert.All(list, h =>
        {
            Assert.Equal("EU", h.Region);
            Assert.Equal("Duo", h.SmallSize);
            Assert.Equal(14, h.SmallBelow);
            Assert.Null(h.ViewChange);
            Assert.Equal(new[] { "Europa (Grand Adventure)", "Dione", "Vera" }, h.Maps);
        });
        Assert.Empty(list[0].Views);
        Assert.Empty(list[1].Views);
        Assert.Equal(new[] { ("Squad FPP", 90), ("Squad TPP", 60) }, list[2].Views);
        Assert.Equal("Squad FPP + TPP", list[2].ComingQueue());
    }

    [Fact]
    public void ParseHours_WithoutNewFields_IsUnchanged()
    {
        var h = Assert.Single(Parse(Real));
        Assert.Empty(h.Views);
        Assert.Equal("", h.SmallSize);
        Assert.Equal(0, h.SmallBelow);
        Assert.Null(h.ViewChange);
        Assert.Equal("Squad FPP", h.QueueAt(At(1798048800)));
        Assert.Equal("Squad FPP", h.ComingQueue());
    }

    [Theory]
    [InlineData("""null""")]
    [InlineData("""7""")]
    [InlineData("""[]""")]
    [InlineData("""[{"queue":"squad-fpp","minutes":90}]""")]
    [InlineData("""[{"queue":"squad-fpp","minutes":0},{"queue":"squad-tpp","minutes":1441}]""")]
    [InlineData("""["x",{"minutes":5},{"queue":"squad-tpp","minutes":"60"},{"queue":"squad-fpp","minutes":90}]""")]
    public void ParseHours_BrokenViews_AreIgnored(string views)
    {
        var h = Assert.Single(Parse($$"""{"hours":[{"queue":"squad-fpp","views":{{views}},"coming":[{"from":100,"until":200}]}]}"""));
        Assert.Empty(h.Views);
    }

    [Theory]
    [InlineData("""null""")]
    [InlineData("""7""")]
    [InlineData("""{}""")]
    [InlineData("""{"size":"duo"}""")]
    [InlineData("""{"below":14}""")]
    [InlineData("""{"size":5,"below":"14"}""")]
    [InlineData("""{"size":"duo","below":-1}""")]
    public void ParseHours_BrokenSmall_IsOff(string small)
    {
        var h = Assert.Single(Parse($$"""{"hours":[{"queue":"squad-fpp","small":{{small}},"coming":[{"from":100,"until":200}]}]}"""));
        Assert.Equal("", h.SmallSize);
        Assert.Equal(0, h.SmallBelow);
    }

    [Theory]
    [InlineData("""null""")]
    [InlineData("""7""")]
    [InlineData("""{"at":150}""")]
    [InlineData("""{"queue":"squad-tpp"}""")]
    [InlineData("""{"at":"150","queue":"squad-tpp"}""")]
    [InlineData("""{"at":999999999999999,"queue":"squad-tpp"}""")]
    public void ParseHours_BrokenViewChange_IsIgnored(string change)
    {
        var h = Assert.Single(Parse($$"""{"hours":[{"queue":"squad-fpp","view_change":{{change}},"coming":[{"from":100,"until":200}]}]}"""));
        Assert.Null(h.ViewChange);
    }

    [Fact]
    public void QueueAt_BeforeAtAndAfterTheSwitch()
    {
        var h = Assert.Single(Parse("""
        {"hours":[{"queue":"squad-fpp","view_change":{"at":150,"queue":"squad-tpp"},"running":{"from":100,"until":200}}]}
        """));
        Assert.Equal((At(150), "Squad TPP"), h.ViewChange);
        Assert.Equal("Squad FPP", h.QueueAt(At(149)));
        Assert.Equal("Squad TPP", h.QueueAt(At(150)));
        Assert.Equal("Squad TPP", h.QueueAt(At(199)));
        Assert.Equal("Squad FPP", h.QueueAt(At(200)));
    }

    // Zwei Zeiten, Wechsel in der ersten bei 1000: FPP 90 Minuten (5400 s), TPP 60 Minuten (3600 s)
    private static MatchHours Rotating(long changeAt = 1000, string changeQueue = "Squad TPP", long until = 50_000) => new()
    {
        Queue = "Squad FPP",
        Times = new() { (At(100), At(until)), (At(100_000), At(150_000)) },
        Views = new() { ("Squad FPP", 90), ("Squad TPP", 60) },
        ViewChange = (At(changeAt), changeQueue)
    };

    [Theory]
    [InlineData(999, "Squad FPP", 1000, "Squad TPP")]       // vor dem Wechsel
    [InlineData(1000, "Squad TPP", 4600, "Squad FPP")]      // genau beim Wechsel
    [InlineData(4599, "Squad TPP", 4600, "Squad FPP")]
    [InlineData(4600, "Squad FPP", 10000, "Squad TPP")]     // nach dem ersten Wechsel
    [InlineData(10000, "Squad TPP", 13600, "Squad FPP")]    // zweiter
    [InlineData(13600, "Squad FPP", 19000, "Squad TPP")]    // dritter
    [InlineData(19000, "Squad TPP", 22600, "Squad FPP")]
    public void QueueAt_KeepsRotatingAfterTheSwitch(long now, string queue, long nextAt, string nextQueue)
    {
        var h = Rotating();
        Assert.Equal(queue, h.QueueAt(At(now)));
        Assert.Equal((At(nextAt), nextQueue), h.NextSwitch(At(now)));
    }

    [Fact]
    public void QueueAt_LaterWindow_StartsWithFirstView()
    {
        var h = Rotating();
        Assert.Equal("Squad FPP", h.QueueAt(At(100_000)));
        Assert.Equal((At(105_400), "Squad TPP"), h.NextSwitch(At(100_000)));
        Assert.Equal("Squad TPP", h.QueueAt(At(105_400)));
        Assert.Equal((At(109_000), "Squad FPP"), h.NextSwitch(At(105_400)));
        Assert.Null(h.NextSwitch(At(60_000)));   // zwischen den Zeiten
    }

    [Fact]
    public void QueueAt_UnknownQueueOrNoViews_StaysOnTheChange()
    {
        var unknown = Rotating(changeQueue: "Duo TPP");
        Assert.Equal("Duo TPP", unknown.QueueAt(At(20_000)));
        Assert.Null(unknown.NextSwitch(At(20_000)));

        var h = new MatchHours { Queue = "Squad FPP", Times = new() { (At(100), At(200)), (At(300), At(400)) }, ViewChange = (At(150), "Squad TPP") };
        Assert.Equal((At(150), "Squad TPP"), h.NextSwitch(At(149)));
        Assert.Equal("Squad TPP", h.QueueAt(At(199)));
        Assert.Null(h.NextSwitch(At(150)));
        Assert.Equal("Squad FPP", h.QueueAt(At(300)));
        Assert.Null(h.NextSwitch(At(300)));
    }

    [Fact]
    public void NextSwitch_AtOrAfterTheWindowEnd_IsNull()
    {
        Assert.Null(Rotating(until: 4600).NextSwitch(At(1000)));
        Assert.Equal((At(4600), "Squad FPP"), Rotating(until: 4601).NextSwitch(At(1000)));
        Assert.Null(Rotating(changeAt: 4600, until: 4600).NextSwitch(At(1000)));
    }

    [Fact]
    public void ComingQueue_Combines()
    {
        static MatchHours With(params string[] queues) => new() { Views = queues.Select(q => (q, 60)).ToList() };
        Assert.Equal("Squad FPP + TPP", With("Squad FPP", "Squad TPP", "Squad FPP").ComingQueue());
        Assert.Equal("Duo FPP + Squad TPP", With("Duo FPP", "Squad TPP").ComingQueue());
        Assert.Equal("", Assert.Single(Parse("""
        {"hours":[{"queue":"squad-fpp","sized":false,"views":[{"queue":"squad-fpp","minutes":90},{"queue":"squad-tpp","minutes":60}],"coming":[{"from":100,"until":200}]}]}
        """)).ComingQueue());
    }
}
