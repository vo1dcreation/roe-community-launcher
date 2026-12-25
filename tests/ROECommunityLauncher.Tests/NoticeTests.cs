using ROECommunityLauncher.Services;
using Xunit;
using Step = ROECommunityLauncher.Services.ConnectionWatch.Step;

namespace ROECommunityLauncher.Tests;

public class NoticeTests
{
    // ---------- Reihenfolge und Begrenzung ----------
    private static readonly (NoticeKind, bool)[] Rows =
    {
        (NoticeKind.News, true), (NoticeKind.Card, true), (NoticeKind.HoursRunning, false),
        (NoticeKind.Maintenance, true), (NoticeKind.Event, true), (NoticeKind.Card, true)
    };

    [Fact]
    public void Arrange_OrdersByPriority_LimitsToThree()
    {
        var (order, hidden) = Notices.Arrange(Rows, showAll: false);
        Assert.Equal(new[] { 3, 1, 5 }, order);
        Assert.Equal(2, hidden);
    }

    [Fact]
    public void Arrange_ShowAll_HidesNothing()
    {
        var (order, hidden) = Notices.Arrange(Rows, showAll: true);
        Assert.Equal(new[] { 3, 1, 5, 4, 0 }, order);
        Assert.Equal(0, hidden);
    }

    [Fact]
    public void Arrange_NothingVisible_IsEmpty() => Assert.Empty(Notices.Arrange(new[] { (NoticeKind.News, false) }, false).Order);

    [Theory]
    [InlineData("event", "x", true, false)]
    [InlineData("event", "matchmaking-1", false, true)]
    public void IsDuplicateEvent_Event(string type, string id, bool sameTournament, bool hoursMatch)
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(1000);
        Assert.True(Notices.IsDuplicateEvent(type, id, at, sameTournament, hoursMatch ? at : null));
    }

    [Fact]
    public void IsDuplicateEvent_Maintenance_Never()
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(1000);
        Assert.False(Notices.IsDuplicateEvent("maintenance", "matchmaking-1", at, true, at));
    }

    [Fact]
    public void EventKind_Maintenance_HasMaintenancePriority()
    {
        Assert.Equal(NoticeKind.Maintenance, Notices.EventKind("maintenance"));
        Assert.Equal(NoticeKind.Event, Notices.EventKind("event"));
    }

    // ---------- Karten ----------
    private static string Card(string id = "c1", string type = "info", string extra = "", long from = 100, long until = 200) =>
        $$"""{"id":"{{id}}","type":"{{type}}","title":{"en":"Title","de":"Titel"},"from":{{from}},"until":{{until}}{{extra}}}""";

    private static CardFeed? Feed(params string[] cards) => CardService.Parse($$"""{"ok":true,"v":1,"cards":[{{string.Join(",", cards)}}],"hours":null}""");

    [Theory]
    [InlineData("")]
    [InlineData("<html>")]
    [InlineData("[]")]
    [InlineData("""{"ok":false,"v":1,"cards":[]}""")]
    [InlineData("""{"ok":true,"v":2,"cards":[]}""")]
    [InlineData("""{"ok":true,"v":1}""")]
    public void Parse_InvalidAnswer_IsNull(string json) => Assert.Null(CardService.Parse(json));

    [Fact]
    public void Parse_SkipsBrokenAndUnknownEntries()
    {
        var feed = Feed("5", "{}", Card("a", "poll"), Card("b", from: 300, until: 200), Card("ok"), Card("ok"))!;
        Assert.Equal("ok", Assert.Single(feed.Cards).Id);
        Assert.Null(feed.Hours);
    }

    [Fact]
    public void Parse_Limits()
    {
        var longText = new string('x', 300);
        var card = $$"""{"id":"a","type":"info","title":{"en":"{{longText}}"},"text":{"en":"a\u0007\nb{{longText}}"},"button":{"en":"{{longText}}"},"from":1,"until":2}""";
        var c = Assert.Single(Feed(card)!.Cards);
        Assert.Equal(80, c.Title["en"].Length);
        Assert.Equal(200, c.Text["en"].Length);
        Assert.StartsWith("ab", c.Text["en"]);
        Assert.Equal(24, c.Button["en"].Length);
        Assert.Equal(6, Feed(Enumerable.Range(0, 9).Select(i => Card("c" + i)).ToArray())!.Cards.Count);
        Assert.Null(CardService.Parse(new string(' ', 256 * 1024 + 1)));
    }

    [Fact]
    public void Parse_Languages_And_Link()
    {
        var c = Assert.Single(Feed(Card(extra: ""","link":"http://roelauncher.com/","at":150"""))!.Cards);
        Assert.Equal("Title", c.Title["en"]);
        Assert.Equal("Titel", c.Title["de"]);
        Assert.Equal("", c.Link);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(150), c.At);
    }

    [Fact]
    public void Parse_Hours_Array()
    {
        var feed = CardService.Parse("""{"ok":true,"v":1,"cards":[],"hours":[{"id":7,"queue":"duo-tpp","coming":[{"from":100,"until":200}]}]}""")!;
        Assert.Equal(7, Assert.Single(feed.Hours!).Id);
    }

    [Fact]
    public void Active_ByClock_Dismissed_MaintenanceFirst_AtMostTwo()
    {
        var cards = Feed(Card("a"), Card("b"), Card("m", "maintenance"), Card("later", from: 180))!.Cards;
        var now = DateTimeOffset.FromUnixTimeSeconds(150);
        Assert.Equal(new[] { "m", "b" }, CardService.Active(cards, now, new[] { "a", "m" }).Select(c => c.Id));
        Assert.Empty(CardService.Active(cards, DateTimeOffset.FromUnixTimeSeconds(200), Array.Empty<string>()));
    }

    [Theory]
    [InlineData("https://roelauncher.com/x")]
    [InlineData("https://www.roelauncher.com")]
    [InlineData("https://ROE-OS.de/app")]
    [InlineData("https://discord.gg/abc")]
    [InlineData("https://discord.com/invite/abc")]
    [InlineData("https://www.twitch.tv/x")]
    [InlineData("https://github.com/vo1dcreation/roe-community-launcher")]
    [InlineData("https://github.com/mschnati/repo")]
    public void LinkAllowed_Yes(string link) => Assert.True(CardService.LinkAllowed(link));

    [Theory]
    [InlineData("")]
    [InlineData("http://roelauncher.com/")]
    [InlineData("https://user@roelauncher.com/")]
    [InlineData("https://@roelauncher.com/")]
    [InlineData("https://roelauncher.com:8443/")]
    [InlineData("https://roe-os.de.evil.com/")]
    [InlineData("https://evil.com/roe-os.de")]
    [InlineData("https://roelauncher.com\\@evil.com")]
    [InlineData("https://github.com/someone/repo")]
    [InlineData("https://github.com/vo1dcreation/../someone/repo")]
    [InlineData("https://github.com/vo1dcreation/%2e%2e/someone/repo")]
    [InlineData("https://github.com/vo1dcreation%2F..%2Fsomeone")]
    [InlineData("https://github.com/vo1dcreation")]
    public void LinkAllowed_No(string link) => Assert.False(CardService.LinkAllowed(link));

    [Fact]
    public void ImageAllowed_OnlySupportHost()
    {
        Assert.True(CardService.ImageAllowed("https://roelauncher.com/a.png", "https://roelauncher.com"));
        Assert.False(CardService.ImageAllowed("https://discord.com/a.png", "https://roelauncher.com"));
    }

    [Fact]
    public void Dismiss_KeepsFifty_DropsOldest()
    {
        var list = new List<string>();
        for (var i = 0; i < 55; i++) CardService.Dismiss(list, "c" + i);
        CardService.Dismiss(list, "c20");
        Assert.Equal(50, list.Count);
        Assert.Equal("c5", list[0]);
        Assert.Equal("c20", list[^1]);
    }

    [Fact]
    public void Hours_ExpireAfterOneDay()
    {
        var at = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var feed = new CardFeed(new(), new()) { At = at };
        Assert.NotNull(feed.HoursAt(at.AddHours(24)));
        Assert.Null(feed.HoursAt(at.AddHours(25)));
    }

    [Fact]
    public void RowKey_IgnoresCountdown_ReactsToVisibleChanges()
    {
        var c = Assert.Single(Feed(Card())!.Cards);
        var key = CardService.RowKey(c, "en", false);
        Assert.Equal(key, CardService.RowKey(c with { At = DateTimeOffset.FromUnixTimeSeconds(999) }, "en", false));
        Assert.NotEqual(key, CardService.RowKey(c, "de", false));
        Assert.NotEqual(key, CardService.RowKey(c, "en", true));
        Assert.NotEqual(key, CardService.RowKey(c with { Id = "c2" }, "en", false));
    }

    // ---------- Verbindungsprüfung ----------
    [Theory]
    [InlineData(true, true, 10, false, Step.Connected)]
    [InlineData(false, false, 500, false, Step.Stop)]
    [InlineData(false, true, 179, false, Step.Wait)]
    [InlineData(false, true, 180, false, Step.Warn)]
    [InlineData(false, true, 300, true, Step.Wait)]
    [InlineData(true, true, 300, true, Step.Connected)]
    public void Decide(bool seen, bool running, int seconds, bool warned, Step expected) =>
        Assert.Equal(expected, ConnectionWatch.Decide(seen, running, TimeSpan.FromSeconds(seconds), warned));
}
