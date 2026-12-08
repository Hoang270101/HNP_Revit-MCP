using VibeRevit.Logic;
using Xunit;

namespace VibeRevit.Tests;

public sealed class ProjectProfileTests
{
    [Fact]
    public void LoadsHousePlan5Profile_AndResolvesSslFflLevels()
    {
        var profile = ProjectProfile.LoadOrDefault();
        Assert.Equal("HNP", profile.ProjectCode);
        Assert.Equal("mm", profile.DefaultUnitSystem);

        Assert.Equal(100, profile.FflOffsetToSslOffsetMm("Yard", 0));
        Assert.Equal(50, profile.FflOffsetToSslOffsetMm("1F", 0));
        Assert.Equal(950, profile.FflOffsetToSslOffsetMm("2F", 900));
        Assert.Equal(70, profile.FflOffsetToSslOffsetMm("3F", 0));
        Assert.Equal(70, profile.FflOffsetToSslOffsetMm("Tum", 0));
    }

    [Fact]
    public void HouseToSiteCoordinates_InvertsY()
    {
        var site = ProjectProfile.HouseToSiteMm(4000, 3800);
        Assert.Equal(4000, site.X);
        Assert.Equal(-3800, site.Y);
    }

    [Theory]
    [InlineData("HNP_WA_EXT-230_Rev", true)]
    [InlineData("HNP_SC_300x300", true)]
    [InlineData("HNP_ME_SolarHeater_300L", true)]
    [InlineData("Generic - 200mm", false)]
    [InlineData("HNP_XX_UnknownAbbr", false)]
    [InlineData("", false)]
    public void NamingStandardValidation(string name, bool expectedValid)
    {
        var profile = ProjectProfile.CreateDefault();
        Assert.Equal(expectedValid, profile.IsValidHnpName(name));
    }
}
