using ROECommunityLauncher.Roe;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class ServerStatsTests
{
    private const string Info = "OK players=18 matches=7 waiting=1 restarting=0";

    private static int Matches(string? info, string? stats) =>
        AccountClient.Total(AccountClient.InfoValues(info), AccountClient.ParseStats(stats).Where(r => !r.Down).ToList(), "matches", r => r.Matches);

    [Fact]
    public void Total_IsTheSumOfTheRegions()
    {
        // Bild vom 30.12.2026: INFO nannte 7 Matches, EU allein 8
        Assert.Equal(8, Matches(Info, "OK 7,eu,17,1,8,EU%20SERVER,up 5,na,1,0,0,NA%20SERVER,up"));
        Assert.Equal(5, Matches(Info, "OK 7,eu,17,1,5,EU%20SERVER,up 5,na,1,0,3,NA%20SERVER,down"));
    }

    [Fact]
    public void Total_FallsBackToInfoWithoutRegions()
    {
        Assert.Equal(7, Matches(Info, null));
        Assert.Equal(0, Matches(null, null));
    }
}
