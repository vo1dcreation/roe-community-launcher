using System.Globalization;
using ROECommunityLauncher.Services;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class NewsServiceTests
{
    private static readonly Uri Base = new("https://example.com/news/news.json");

    [Fact]
    public void Parse_ValidEntry_IsReturned()
    {
        const string json = """
        { "version": 1, "items": [ {
            "id": "patch-1", "type": "PATCH", "date": "2020-01-02",
            "title": { "de": "Titel", "en": "Title" },
            "text": { "en": "Body" },
            "link": "https://example.com/x"
        } ] }
        """;
        var list = NewsService.Parse(json, Base, null);
        var e = Assert.Single(list);
        Assert.Equal("patch-1", e.Id);
        Assert.Equal("patch", e.Type);
        Assert.Equal(new DateTime(2020, 1, 2), e.Date);
        Assert.Equal("Title", e.Title["en"]);
        Assert.Equal("Body", e.Text["en"]);
        Assert.Equal("https://example.com/x", e.Link);
        Assert.Null(e.Start);
    }

    [Fact]
    public void Parse_SkipsInvalidEntries_KeepsTheRest()
    {
        const string json = """
        { "items": [
          { "id": "ok", "date": "2020-01-01", "title": { "en": "A" } },
          { "id": "ok", "date": "2020-01-01", "title": { "en": "duplicate id" } },
          { "id": "bad id!", "date": "2020-01-01", "title": { "en": "B" } },
          { "id": "baddate", "date": "01.01.2020", "title": { "en": "C" } },
          { "id": "future", "date": "2999-01-01", "title": { "en": "D" } },
          { "id": "expired", "date": "2020-01-01", "until": "2020-02-01", "title": { "en": "E" } },
          { "id": "notitle", "date": "2020-01-01", "title": { "xx1": "F" } }
        ] }
        """;
        var list = NewsService.Parse(json, Base, null);
        var e = Assert.Single(list);
        Assert.Equal("ok", e.Id);
        Assert.Equal("A", e.Title["en"]);
    }

    [Fact]
    public void Parse_UnknownTypeBecomesInfo_NonHttpsLinkIsRemoved()
    {
        const string json = """
        { "items": [ { "id": "a", "type": "weird", "date": "2020-01-01", "title": { "en": "A" }, "link": "http://example.com" } ] }
        """;
        var e = Assert.Single(NewsService.Parse(json, Base, null));
        Assert.Equal("info", e.Type);
        Assert.Equal("", e.Link);
    }

    [Fact]
    public void Parse_SortsPinnedFirstThenNewestFirst()
    {
        const string json = """
        { "items": [
          { "id": "old", "date": "2020-01-01", "title": { "en": "old" } },
          { "id": "new", "date": "2020-06-01", "title": { "en": "new" } },
          { "id": "pin", "date": "2019-01-01", "pinned": true, "title": { "en": "pin" } }
        ] }
        """;
        var ids = NewsService.Parse(json, Base, null).Select(n => n.Id).ToArray();
        Assert.Equal(new[] { "pin", "new", "old" }, ids);
    }

    [Fact]
    public void Parse_ImageMustStayInFeedFolder()
    {
        const string json = """
        { "items": [
          { "id": "a", "date": "2020-01-01", "title": { "en": "A" }, "image": "images/a.jpg" },
          { "id": "b", "date": "2020-01-01", "title": { "en": "B" }, "image": "../b.jpg" },
          { "id": "c", "date": "2020-01-01", "title": { "en": "C" }, "image": "images/c.gif" }
        ] }
        """;
        var byId = NewsService.Parse(json, Base, null).ToDictionary(n => n.Id);
        Assert.Equal("https://example.com/news/images/a.jpg", byId["a"].Image);
        Assert.Equal("", byId["b"].Image);
        Assert.Equal("", byId["c"].Image);
    }

    [Fact]
    public void Parse_EventWithoutEnd_EndsThreeHoursAfterStart()
    {
        const string json = """
        { "items": [ { "id": "ev", "type": "event", "date": "2020-01-01", "title": { "en": "E" }, "start": "2026-12-05T20:00+01:00" } ] }
        """;
        var e = Assert.Single(NewsService.Parse(json, Base, null));
        Assert.NotNull(e.Start);
        Assert.Equal(e.Start!.Value.AddHours(3), e.End!.Value);
    }

    [Fact]
    public void Parse_TooLarge_Throws()
    {
        var json = "{\"items\":[],\"pad\":\"" + new string('x', 256 * 1024) + "\"}";
        Assert.Throws<System.IO.InvalidDataException>(() => NewsService.Parse(json, Base, null));
    }

    [Fact]
    public void ParseWhen_WithOffset_KeepsOffset()
    {
        var r = NewsService.ParseWhen("2026-12-05T20:00+01:00");
        Assert.NotNull(r);
        Assert.Equal(TimeSpan.FromHours(1), r!.Value.Offset);
        Assert.Equal(new DateTime(2026, 12, 5, 19, 0, 0), r.Value.UtcDateTime);
    }

    [Fact]
    public void ParseWhen_BerlinWinterTime_IsPlusOne()
    {
        var r = NewsService.ParseWhen("2026-12-05 20:00");
        Assert.NotNull(r);
        Assert.Equal(TimeSpan.FromHours(1), r!.Value.Offset);
        Assert.Equal(new DateTime(2026, 12, 5, 19, 0, 0), r.Value.UtcDateTime);
    }

    [Fact]
    public void ParseWhen_BerlinSummerTime_IsPlusTwo()
    {
        var r = NewsService.ParseWhen("2026-07-01T20:00");
        Assert.NotNull(r);
        Assert.Equal(TimeSpan.FromHours(2), r!.Value.Offset);
        Assert.Equal(new DateTime(2026, 7, 1, 18, 0, 0), r.Value.UtcDateTime);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("garbage")]
    [InlineData("05.12.2026 20:00")]
    [InlineData("2026-12-05")]
    [InlineData("2026-12-05T20:00+01:00 and a lot of trailing text to pass 40")]
    public void ParseWhen_Invalid_ReturnsNull(string? text) => Assert.Null(NewsService.ParseWhen(text));
}
