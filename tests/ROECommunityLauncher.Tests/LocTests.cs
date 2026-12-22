using ROECommunityLauncher.Services;
using Xunit;

namespace ROECommunityLauncher.Tests;

// Loc.Lang ist globaler Zustand: jeder Test stellt ihn danach auf Englisch zurueck.
public class LocTests
{
    [Fact]
    public void T_KnownKey_ReturnsTextInSelectedLanguage()
    {
        try
        {
            Loc.Set("de");
            Assert.Equal("SPIELEN", Loc.T("nav_play"));
            Loc.Set("en");
            Assert.Equal(Strings.En["nav_play"], Loc.T("nav_play"));
        }
        finally { Loc.Set("en"); }
    }

    [Fact]
    public void T_FormatsPlaceholders()
    {
        try
        {
            Loc.Set("de");
            Assert.Equal("VERSION 1.2", Loc.T("side_version", "1.2"));
        }
        finally { Loc.Set("en"); }
    }

    [Fact]
    public void T_UnknownKey_ReturnsKey()
    {
        Loc.Set("en");
        Assert.Equal("no_such_key_xyz", Loc.T("no_such_key_xyz"));
    }

    [Fact]
    public void T_BadFormat_ReturnsRawText()
    {
        Loc.Set("en");
        Assert.Equal("x{0}{1}", Loc.T("x{0}{1}", "only one"));
    }

    [Fact]
    public void Set_UnknownLanguage_FallsBackToEnglish()
    {
        try
        {
            Loc.Set("xx");
            Assert.Equal("en", Loc.Lang);
        }
        finally { Loc.Set("en"); }
    }

    [Theory]
    [InlineData("de", "de")]
    [InlineData("ar", "ar")]
    [InlineData("fr", "en")]
    [InlineData("", "en")]
    [InlineData(null, "en")]
    public void Detect_ReturnsSupportedOrEnglish(string? configured, string expected) => Assert.Equal(expected, Loc.Detect(configured));

    [Fact]
    public void Strings_AllLanguagesHaveNonEmptyTextForEveryKey()
    {
        var tables = new Dictionary<string, Dictionary<string, string>>
        {
            ["de"] = Strings.De, ["en"] = Strings.En, ["zh"] = Strings.Zh, ["ru"] = Strings.Ru, ["ar"] = Strings.Ar,
        };
        Assert.Equal(Loc.Languages.Select(l => l.Code).OrderBy(c => c), tables.Keys.OrderBy(c => c));
        var keys = Strings.De.Keys.ToList();
        Assert.NotEmpty(keys);
        foreach (var (lang, table) in tables)
        {
            Assert.Equal(keys.Count, table.Count);
            foreach (var key in keys)
            {
                Assert.True(table.TryGetValue(key, out var text), $"{lang}: missing key {key}");
                Assert.False(string.IsNullOrWhiteSpace(text), $"{lang}: empty text for {key}");
            }
        }
    }
}
