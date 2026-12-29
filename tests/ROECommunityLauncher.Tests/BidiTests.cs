using ROECommunityLauncher.Services;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class BidiTests
{
    [Theory]
    [InlineData("ar", "\u200F")]
    [InlineData("en", "\u200E")]
    [InlineData("ru", "\u200E")]
    public void Name_AppendsMarkOfUiDirection(string lang, string mark) =>
        Assert.Equal("Eisfuchs" + mark, Bidi.Name("Eisfuchs", lang));

    [Fact]
    public void Ltr_WrapsOnBothSides() => Assert.Equal("\u200E#8\u200E", Bidi.Ltr("#8"));
}
