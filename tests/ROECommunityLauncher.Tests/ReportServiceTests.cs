using ROECommunityLauncher.Models;
using ROECommunityLauncher.Services;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class ReportServiceTests
{
    [Fact]
    public void RequestIdFor_SameUntilContentChangesOrForgotten()
    {
        var a = ReportService.RequestIdFor("text a", "t1");
        Assert.Matches("^[0-9a-f]{32}$", a);
        Assert.Equal(a, ReportService.RequestIdFor("text a", "t1"));
        var b = ReportService.RequestIdFor("text b", "t1");
        Assert.NotEqual(a, b);
        ReportService.ForgetRequest("t1");
        Assert.NotEqual(b, ReportService.RequestIdFor("text b", "t1"));
    }

    [Fact]
    public void ReportKey_ChangesWithPlayerInput_NotWithLogText()
    {
        var r = new ReportService.Report("other", "desc", "", false, "sys", "", "log 1");
        var key = ReportService.ReportKey(r, null);
        Assert.Equal(key, ReportService.ReportKey(r with { Log = "log 2", System = "sys 2" }, null));
        Assert.NotEqual(key, ReportService.ReportKey(r with { Contact = "a@b.de" }, null));
        Assert.NotEqual(key, ReportService.ReportKey(r with { Notify = true }, null));
        Assert.NotEqual(key, ReportService.ReportKey(r with { Log = "" }, null));
        Assert.NotEqual(key, ReportService.ReportKey(r with { Diagnostics = "ping" }, null));
        Assert.NotEqual(key, ReportService.ReportKey(r, new ReportService.TicketAccount("s", "n", "o")));
    }

    [Fact]
    public void SelectRefs_OpenBeforeClosed_LimitedToTen()
    {
        var day = new DateTime(2026, 12, 1);
        var tickets = Enumerable.Range(0, 12)
            .Select(i => new TicketRef { Ticket = "T" + i, Code = "C", Created = day.AddDays(i), Status = i < 9 ? "open" : "closed" })
            .Append(new TicketRef { Ticket = "account", Created = day.AddDays(30) })
            .ToList();
        Assert.Equal(new[] { "T8", "T7", "T6", "T5", "T4", "T3", "T2", "T1", "T0", "T11" }, ReportService.SelectRefs(tickets).Select(t => t.Ticket));
        Assert.Equal("T9", ReportService.SelectRefs(tickets, "T9")[0].Ticket);
    }

    [Fact]
    public void ParseTickets_ReadsMessages()
    {
        var t = Assert.Single(ReportService.ParseTickets("""
            {"tickets":[{"ticket":"RoE-AB12CD","status":"open","messages":[
              {"from":"team","at":"2026-12-16T09:12:40Z","text":"Hi\u0007\nthere"},
              {"from":"you","at":"2026-12-16T10:00:00Z","text":"Ok"}]}]}
            """));
        Assert.NotNull(t.Messages);
        Assert.Equal(2, t.Messages!.Count);
        Assert.True(t.Messages[0].Team);
        Assert.Equal("Hi\nthere", t.Messages[0].Text);
        Assert.False(t.Messages[1].Team);
    }

    [Fact]
    public void ParseTickets_WithoutMessages_KeepsAnswer()
    {
        var t = Assert.Single(ReportService.ParseTickets("""{"tickets":[{"ticket":"RoE-AB12CD","answer":"Fixed"}]}"""));
        Assert.Null(t.Messages);
        Assert.Equal("Fixed", t.Answer);
    }

    [Fact]
    public void ParseTickets_RefusesBadValues()
    {
        var list = ReportService.ParseTickets("""
            {"tickets":[5,{"ticket":"../x"},{"ticket":"RoE-AB12CD","messages":[
              1,{"from":"admin","text":"x"},{"from":"team","text":7},{"from":"you","text":"  "}]}]}
            """);
        Assert.Empty(Assert.Single(list).Messages!);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData(" a \n ", false)]
    [InlineData("ok", true)]
    public void ReplyLongEnough_CountsVisibleCharacters(string text, bool expected) => Assert.Equal(expected, ReportService.ReplyLongEnough(text));
}
