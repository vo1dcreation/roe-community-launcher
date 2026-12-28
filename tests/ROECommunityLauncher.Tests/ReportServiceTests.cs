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
