using ROECommunityLauncher.Games;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class KlondikeTests
{
    private static List<int> AllIds(Klondike g) =>
        g.Tab.SelectMany(c => c).Concat(g.Stock).Concat(g.Waste).Concat(g.Found.SelectMany(f => f)).Select(c => c.Id).ToList();

    [Fact]
    public void Deal_HasLayoutAnd52DistinctCards()
    {
        var g = Klondike.Deal(42);
        for (var c = 0; c < 7; c++)
        {
            Assert.Equal(c + 1, g.Tab[c].Count);
            Assert.True(g.Tab[c][^1].Up);
            Assert.All(g.Tab[c].Take(c), card => Assert.False(card.Up));
        }
        Assert.Equal(24, g.Stock.Count);
        Assert.Empty(g.Waste);
        var ids = AllIds(g);
        Assert.Equal(52, ids.Count);
        Assert.Equal(Enumerable.Range(1, 52), ids.OrderBy(i => i));
        Assert.Equal(42, g.Seed);
        Assert.False(g.Started);
    }

    [Fact]
    public void Deal_SameSeed_SameLayout() => Assert.Equal(Klondike.Deal(1234).Encode(), Klondike.Deal(1234).Encode());

    [Fact]
    public void Deal_DifferentSeed_DifferentLayout() => Assert.NotEqual(Klondike.Deal(1).Encode(), Klondike.Deal(2).Encode());

    [Fact]
    public void EncodeDecode_RoundTrip()
    {
        var g = Klondike.Deal(7);
        Assert.True(g.Draw());
        var text = g.Encode();
        var back = Klondike.Decode(text);
        Assert.NotNull(back);
        Assert.Equal(text, back!.Encode());
        Assert.Equal(7, back.Seed);
        Assert.Equal(1, back.Moves);
        Assert.Single(back.Waste);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("1|2|3")]
    public void Decode_Invalid_ReturnsNull(string? text) => Assert.Null(Klondike.Decode(text));

    [Fact]
    public void Draw_ThenUndo_RestoresState()
    {
        var g = Klondike.Deal(99);
        var before = g.Encode();
        Assert.True(g.Draw());
        Assert.Equal(23, g.Stock.Count);
        Assert.Single(g.Waste);
        Assert.True(g.CanUndo);
        g.Undo();
        Assert.Equal(before, g.Encode());
    }

    [Fact]
    public void FirstSolvableSeed_ReturnsSolvableDeal()
    {
        var seed = KlondikeSolver.FirstSolvableSeed(1);
        Assert.InRange(seed, 1, 80);
        Assert.True(KlondikeSolver.Solvable(Klondike.Deal(seed)));
    }
}
