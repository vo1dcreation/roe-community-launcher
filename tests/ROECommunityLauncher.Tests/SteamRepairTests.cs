using ROECommunityLauncher.Roe;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class SteamRepairTests
{
    private const string Steam = @"C:\Steam\steamapps\common\Ring of Elysium";
    private static readonly string[] Installs = { Steam };

    [Theory]
    [InlineData(@"SFC\UI.sfc|changed")]
    [InlineData(@"SFC\UI.sfc|missing")]
    public void Offered_WhenFileChangedOrMissing(string entry) =>
        Assert.True(GameFiles.CanRepairInSteam(new[] { "dinput8.dll|added", entry }, Steam, Installs));

    [Fact]
    public void NotOffered_WhenFilesWereOnlyAdded() =>
        Assert.False(GameFiles.CanRepairInSteam(new[] { "dinput8.dll|added", "version.dll|added" }, Steam, Installs));

    [Fact]
    public void NotOffered_OutsideTheSteamFolder()
    {
        var found = new[] { @"SFC\UI.sfc|changed" };
        Assert.False(GameFiles.CanRepairInSteam(found, @"D:\Games\Ring of Elysium", Installs));
        Assert.False(GameFiles.CanRepairInSteam(found, Steam, System.Array.Empty<string>()));
    }

    [Fact]
    public void SteamInstall_DoesNotDependOnChangedFiles()
    {
        Assert.True(GameFiles.IsSteamInstall(Steam, Installs));
        Assert.True(GameFiles.IsSteamInstall(Steam + @"\XVersion", Installs));
        Assert.False(GameFiles.IsSteamInstall(@"D:\Games\Ring of Elysium", Installs));
        Assert.False(GameFiles.IsSteamInstall(Steam, System.Array.Empty<string>()));
    }

    [Theory]
    [InlineData(Steam + @"\")]
    [InlineData(Steam + @"\XVersion")]
    [InlineData(@"c:\steam\STEAMAPPS\common\ring of elysium")]
    public void Offered_RegardlessOfSpelling(string client) =>
        Assert.True(GameFiles.CanRepairInSteam(new[] { @"SFC\UI.sfc|changed" }, client, Installs));
}
