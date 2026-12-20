using ROECommunityLauncher.Services;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class UpdateServiceTests
{
    // Regex: ^[A-Za-z0-9-]{1,39}/[A-Za-z0-9._-]{1,100}$
    [Theory]
    [InlineData("owner/repo")]
    [InlineData("vo1dhaX/roe-community-launcher")]
    [InlineData("a/b")]
    [InlineData("Owner-1/repo.name_2")]
    public void Configured_ValidRepo_ReturnsTrue(string repo) => Assert.True(UpdateService.Configured(repo));

    [Theory]
    [InlineData("")]
    [InlineData("owner")]
    [InlineData("owner/")]
    [InlineData("/repo")]
    [InlineData("owner/repo/extra")]
    [InlineData("own er/repo")]
    [InlineData("owner/repo ")]
    [InlineData("owner/re po")]
    [InlineData("under_score/repo")]
    [InlineData("https://github.com/owner/repo")]
    public void Configured_InvalidRepo_ReturnsFalse(string repo) => Assert.False(UpdateService.Configured(repo));

    [Fact]
    public void Configured_TooLongOwner_ReturnsFalse() => Assert.False(UpdateService.Configured(new string('a', 40) + "/repo"));

    [Fact]
    public void Configured_MaxLengths_ReturnsTrue() => Assert.True(UpdateService.Configured(new string('a', 39) + "/" + new string('b', 100)));

    [Fact]
    public void Configured_Null_ReturnsFalse() => Assert.False(UpdateService.Configured(null!));
}
