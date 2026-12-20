using ROECommunityLauncher.Games;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class MinesweeperTests
{
    private static int CountMines(Minesweeper g)
    {
        var n = 0;
        for (var x = 0; x < g.W; x++) for (var y = 0; y < g.H; y++) if (g.IsMine(x, y)) n++;
        return n;
    }

    [Theory]
    [InlineData("easy", 9, 9, 10)]
    [InlineData("medium", 16, 16, 40)]
    [InlineData("hard", 30, 16, 99)]
    [InlineData("unknown", 9, 9, 10)]
    public void Constructor_UsesLevel(string level, int w, int h, int mines)
    {
        var g = new Minesweeper(level);
        Assert.Equal((w, h, mines), (g.W, g.H, g.Mines));
        Assert.False(g.Started);
        Assert.False(g.Over);
    }

    [Fact]
    public void FirstOpen_PlacesMinesAwayFromStartAndOpensIt()
    {
        var g = new Minesweeper("easy");
        Assert.True(g.Open(4, 4));
        Assert.True(g.Started);
        Assert.False(g.Lost);
        Assert.Equal(Minesweeper.Cell.Open, g.State(4, 4));
        Assert.Equal(10, CountMines(g));
        for (var x = 3; x <= 5; x++) for (var y = 3; y <= 5; y++) Assert.False(g.IsMine(x, y));
        Assert.Equal(0, g.Near(4, 4));
    }

    [Fact]
    public void ToggleFlag_FlagsAndUnflags()
    {
        var g = new Minesweeper("easy");
        Assert.Equal(10, g.FlagsLeft);
        Assert.True(g.ToggleFlag(0, 0));
        Assert.Equal(Minesweeper.Cell.Flag, g.State(0, 0));
        Assert.Equal(9, g.FlagsLeft);
        Assert.False(g.Open(0, 0)); // Flagge schuetzt vor dem Aufdecken
        Assert.True(g.ToggleFlag(0, 0));
        Assert.Equal(Minesweeper.Cell.Covered, g.State(0, 0));
        Assert.Equal(10, g.FlagsLeft);
    }

    [Fact]
    public void ToggleFlag_OnOpenCell_ReturnsFalse()
    {
        var g = new Minesweeper("easy");
        g.Open(4, 4);
        Assert.False(g.ToggleFlag(4, 4));
    }

    [Fact]
    public void OpeningAMine_LosesTheGame()
    {
        var g = new Minesweeper("easy");
        g.Open(4, 4);
        var (mx, my) = FindMine(g);
        g.Open(mx, my);
        Assert.True(g.Lost);
        Assert.True(g.Over);
        Assert.Equal((mx, my), g.Hit);
        Assert.False(g.Open(0, 0));
        Assert.False(g.ToggleFlag(0, 0));
    }

    [Fact]
    public void OpeningAllSafeCells_WinsTheGame()
    {
        var g = new Minesweeper("easy");
        g.Open(4, 4);
        for (var x = 0; x < g.W; x++)
            for (var y = 0; y < g.H; y++)
                if (!g.IsMine(x, y) && g.State(x, y) == Minesweeper.Cell.Covered) g.Open(x, y);
        Assert.True(g.Won);
        Assert.False(g.Lost);
    }

    private static (int X, int Y) FindMine(Minesweeper g)
    {
        for (var x = 0; x < g.W; x++) for (var y = 0; y < g.H; y++) if (g.IsMine(x, y)) return (x, y);
        throw new InvalidOperationException("no mine placed");
    }
}
