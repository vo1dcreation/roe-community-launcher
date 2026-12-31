using ROECommunityLauncher.Roe;
using ROECommunityLauncher.Services;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class BotLevelTests
{
    [Fact]
    public void LevelText_KnownWordsOnly()
    {
        var easy = LiveMatch.LevelText("easy");
        var medium = LiveMatch.LevelText("medium");
        Assert.NotEqual("", easy);
        Assert.Equal($"{easy}/{medium}", LiveMatch.LevelText("easy-medium"));
        foreach (var bad in new[] { "", "nightmare", "easy-nightmare", "easy-", "-" }) Assert.Equal("", LiveMatch.LevelText(bad));
    }

    [Fact]
    public void Details_ShowTheLevelOnlyWithBots()
    {
        var easy = LiveMatch.LevelText("easy");
        Assert.Contains(easy, new LiveMatch { Tags = "SOLO", Bots = 5, BotLevel = easy }.Details);
        Assert.Equal("SOLO", new LiveMatch { Tags = "SOLO", Bots = 0, BotLevel = easy }.Details);
        Assert.Equal("SOLO", new LiveMatch { Tags = "SOLO", Bots = 5 }.Details);
        Assert.Equal("SOLO", new LiveMatch { Tags = "SOLO", Bots = 5, BotLevel = easy, Private = true }.Details);
    }

    [Fact]
    public void ExistingAccounts_OnlyUsableOnes()
    {
        static RoeAccount A(string name, string token = "x") => new() { Name = name, Token = token };
        Assert.Equal("", MainWindow.ExistingAccounts([null]));
        Assert.Equal("", MainWindow.ExistingAccounts([A("old", ""), null]));
        Assert.Equal("a, b", MainWindow.ExistingAccounts([A("a"), A("old", ""), A("b"), null]));
        Assert.Equal("a, b, c …", MainWindow.ExistingAccounts([A("a"), A("b"), A("c"), A("d"), null]));
    }
}
