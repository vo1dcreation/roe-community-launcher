using System.Text.Json;
using ROECommunityLauncher.Models;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class UserSettingsTests
{
    [Fact]
    public void Defaults_AreAsDeclared()
    {
        var s = new UserSettings();
        Assert.Equal("", s.Language);
        Assert.False(s.SetupDone);
        Assert.False(s.SkipFileCheck);
        Assert.True(s.CheckUpdates);
        Assert.True(s.ChatFlash);
        Assert.True(s.ChatStore);
        Assert.True(s.NotifyOnline);
        Assert.False(s.NotifyMatch);
        Assert.False(s.NotifyWhilePlaying);
        Assert.True(s.TrayOnClose);
        Assert.True(s.CommunityOnline);
        Assert.True(s.DiscordStatus);
        Assert.False(s.PrivacyShown);
        Assert.Equal(0, s.PlayCount);
        Assert.Empty(s.SeenNews);
        Assert.Empty(s.HiddenPlayers);
        Assert.Empty(s.ClosedChats);
    }

    [Fact]
    public void JsonRoundTrip_KeepsValues()
    {
        var s = new UserSettings
        {
            Language = "de",
            SetupDone = true,
            CheckUpdates = false,
            LastServer = "srv1",
            PlayCount = 7,
            NotifyMatch = true,
            TrayOnClose = false,
        };
        s.SeenNews.Add("news-1");
        s.HiddenPlayers.Add("Player");
        s.ClosedChats["bob"] = 123456789012L;
        s.Tickets.Add(new TicketRef { Ticket = "T1", Code = "C1", Created = new DateTime(2026, 1, 2, 3, 4, 5), Status = "open" });
        s.PendingRenames.Add(new PendingRename { Server = "s", Old = "a", New = "b" });

        var json = JsonSerializer.Serialize(s, Json.Options);
        var back = JsonSerializer.Deserialize<UserSettings>(json, Json.Options);

        Assert.NotNull(back);
        Assert.Equal("de", back!.Language);
        Assert.True(back.SetupDone);
        Assert.False(back.CheckUpdates);
        Assert.Equal("srv1", back.LastServer);
        Assert.Equal(7, back.PlayCount);
        Assert.True(back.NotifyMatch);
        Assert.False(back.TrayOnClose);
        Assert.Equal(new[] { "news-1" }, back.SeenNews);
        Assert.Equal(new[] { "Player" }, back.HiddenPlayers);
        Assert.Equal(123456789012L, back.ClosedChats["bob"]);
        var t = Assert.Single(back.Tickets);
        Assert.Equal(("T1", "C1", "open"), (t.Ticket, t.Code, t.Status));
        Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5), t.Created);
        var r = Assert.Single(back.PendingRenames);
        Assert.Equal(("s", "a", "b"), (r.Server, r.Old, r.New));
    }

    [Fact]
    public void Deserialize_EmptyObject_GivesDefaults_AndIsCaseInsensitive()
    {
        var s = JsonSerializer.Deserialize<UserSettings>("{ \"LANGUAGE\": \"ru\" }", Json.Options);
        Assert.NotNull(s);
        Assert.Equal("ru", s!.Language);
        Assert.True(s.CheckUpdates);
    }
}
