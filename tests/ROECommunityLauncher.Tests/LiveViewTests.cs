using ROECommunityLauncher.Services;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class LiveViewTests
{
    private static LiveRoom Room(string queue, bool training = false, string mode = "") => new() { Queue = queue, Training = training, Mode = mode };
    private static LiveQueue Queue(string queue, int searching, int wait, bool training = false, string mode = "") =>
        new() { Queue = queue, Searching = searching, Wait = wait, Training = training, Mode = mode };
    private static LiveMatch Match(int players, int elapsed, bool custom = false, bool training = false) =>
        new() { Players = players, Elapsed = elapsed, Custom = custom, Training = training };
    private static LiveRegion Region(int searching, bool up = true) => new() { Searching = searching, Up = up };

    [Fact]
    public void MergeQueues_AttachesToFirstMatchingRoom()
    {
        var rooms = new List<LiveRoom> { Room("squad-fpp"), Room("squad-fpp"), Room("solo-tpp") };
        var (merged, rest) = LiveRegion.MergeQueues(rooms, new[] { Queue("squad-fpp", 1, 136), Queue("duo-tpp", 3, 10), Queue("squad-fpp", 2, 20, mode: "normal") });
        Assert.Equal(3, merged[0].Searching);
        Assert.Equal(136, merged[0].Wait);
        Assert.Equal(0, merged[1].Searching);
        Assert.Equal("duo-tpp", Assert.Single(rest).Queue);
        Assert.Equal(0, rooms[0].Searching);   // Eingabe unverändert
    }

    [Fact]
    public void MergeQueues_KeepsOtherTrainingAndMode()
    {
        var (merged, rest) = LiveRegion.MergeQueues(new[] { Room("solo-tpp", mode: "normal") },
            new[] { Queue("solo-tpp", 1, 5, training: true), Queue("solo-tpp", 1, 5, mode: "pirate") });
        Assert.Equal(0, Assert.Single(merged).Searching);
        Assert.Equal(2, rest.Count);
    }

    [Fact]
    public void Groups_SplitAndSortMatches()
    {
        var r = new LiveRegion
        {
            Matches = new() { Match(20, 500), Match(60, 100), Match(60, 900), Match(30, 50, training: true), Match(10, 5, custom: true), Match(40, 5, custom: true) },
            Customs = new() { new LiveRoom() }
        };
        Assert.Equal(new[] { 900, 100, 500 }, r.NormalMatches.Select(m => m.Elapsed));
        Assert.Single(r.TrainingMatches);
        Assert.Equal(new[] { 40, 10 }, r.CustomMatches.Select(m => m.Players));
        Assert.Equal(4, r.RunningCount);
        Assert.Equal(3, r.CustomCount);
        Assert.Equal("running", r.DefaultTab);
    }

    [Fact]
    public void Digest_TakesThreePerGroupAndCountsTheRest()
    {
        var r = new LiveRegion
        {
            Rooms = new() { Room("a"), Room("b") },
            Queues = new() { Queue("c", 1, 1), Queue("d", 1, 1) },
            Matches = new() { Match(1, 1), Match(2, 1), Match(3, 1), Match(4, 1), Match(5, 1), Match(6, 1, training: true), Match(7, 1, custom: true) }
        };
        var d = r.Digest();
        Assert.Equal(2, d.Rooms.Count);
        Assert.Equal("c", Assert.Single(d.Queues).Queue);
        Assert.Equal(new[] { 5, 4, 3 }, d.Running.Select(m => m.Players));
        Assert.Equal(0, d.CustomOpen);
        Assert.Equal(1, d.CustomRunning);
        Assert.Equal(1, d.Training);
        Assert.Equal(3, d.Hidden);
    }

    [Fact]
    public void DefaultTab_JoinFirst_CustomsLast()
    {
        Assert.Equal("join", new LiveRegion { Queues = new() { Queue("a", 1, 1) } }.DefaultTab);
        Assert.Equal("customs", new LiveRegion().DefaultTab);
    }

    [Fact]
    public void TopSearching_NeedsStrictLeaderAndTwoRegions()
    {
        var best = Region(3);
        Assert.Same(best, LiveRegion.TopSearching(new[] { Region(1), best, Region(0, up: false) }));
        Assert.Null(LiveRegion.TopSearching(new[] { Region(2), Region(2) }));
        Assert.Null(LiveRegion.TopSearching(new[] { Region(5), Region(0, up: false) }));
        Assert.Null(LiveRegion.TopSearching(new[] { Region(0), Region(0) }));
    }

    [Fact]
    public void Schedule_SortsAcrossEntries_SkipsRunning_LimitsRows()
    {
        static DateTimeOffset At(long s) => DateTimeOffset.FromUnixTimeSeconds(s);
        var a = new MatchHours { Queue = "A", Times = new() { (At(0), At(200)), (At(300), At(400)), (At(700), At(800)), (At(900), At(950)) } };
        var b = new MatchHours { Queue = "B", Times = new() { (At(250), At(280)), (At(500), At(600)) } };
        var rows = MatchHours.Schedule(new[] { a, b }, At(100));
        Assert.Equal(new[] { "B", "A", "B", "A" }, rows.Select(x => x.Hours.Queue));
        Assert.Equal(new[] { At(250), At(300), At(500), At(700) }, rows.Select(x => x.From));
    }
}
