using ROECommunityLauncher.Roe;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class FriendTests
{
    [Theory]
    [InlineData("match", false, true)]      // im Spiel
    [InlineData("offline", true, true)]     // nur Launcher offen
    [InlineData("offline", false, false)]   // weder noch
    public void Online_CountsGameOrLauncher(string state, bool launcher, bool expected) =>
        Assert.Equal(expected, new SocialClient.Friend { State = state, Launcher = launcher }.Online);
}
