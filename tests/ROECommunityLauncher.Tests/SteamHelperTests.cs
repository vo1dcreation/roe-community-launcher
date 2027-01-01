using ROECommunityLauncher.Services;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class SteamHelperTests
{
    /// <summary>Spielt den Ablauf mit einer gedachten Uhr durch: Was ist nach wie vielen Millisekunden wahr?</summary>
    private static (string Result, int Ms, int Started) Run(Func<int, bool> launcher, Func<int, bool> listening, Func<int, bool> session, Func<int, bool> game)
    {
        int now = 0, started = 0;
        var result = SteamHelper.Wait(() => launcher(now), () => started++, () => listening(now), () => session(now), () => game(now), ms =>
        {
            now += ms;
            Assert.True(now < 10_000_000, "helper never ends");
        });
        return (result, now, started);
    }

    [Fact]
    public void OpenLauncher_IsNotStartedAgain_AndHelperLivesUntilTheGameEnds()
    {
        var (result, ms, started) = Run(_ => true, _ => true, t => t is >= 500 and < 600_000, t => t is >= 5_000 and < 599_000);
        Assert.Equal(("fertig", 0), (result, started));
        Assert.InRange(ms, 600_000, 603_000);
    }

    [Fact]
    public void WithoutLauncher_StartsItOnceAndWaitsForIt()
    {
        var (result, ms, started) = Run(t => t >= 3_000, t => t >= 20_000, t => t is >= 21_000 and < 90_000, _ => false);
        Assert.Equal(("fertig", 1), (result, started));
        Assert.InRange(ms, 90_000, 91_000);
    }

    [Fact]
    public void LauncherClosedDuringTheGame_PlaytimeGoesOn()
    {
        var (result, ms, _) = Run(t => t < 60_000, _ => true, t => t < 60_000, t => t < 300_000);
        Assert.Equal("fertig", result);
        Assert.InRange(ms, 300_000, 303_000);
    }

    [Fact]
    public void GivesUp_WithoutLauncherOrAcceptance()
    {
        var (none, msNone, _) = Run(_ => false, _ => false, _ => false, _ => true);
        Assert.Equal("kein Launcher", none);
        Assert.InRange(msNone, 29_000, 31_000);
        var (busy, msBusy, _) = Run(_ => true, _ => true, _ => false, _ => true);   // Spiel lief schon ohne Steam
        Assert.Equal("Start nicht angenommen", busy);
        Assert.InRange(msBusy, 29_000, 31_000);
    }

    [Fact]
    public void Session_IsVisibleWhileOpen()
    {
        Assert.False(SteamHelper.SessionOpen());
        using (SteamHelper.OpenSession()) Assert.True(SteamHelper.SessionOpen());
        Assert.False(SteamHelper.SessionOpen());
    }
}
