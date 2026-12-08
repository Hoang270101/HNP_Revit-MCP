using VibeRevit.Contracts;
using VibeRevit.Logic;
using Xunit;

namespace VibeRevit.Tests;

public sealed class UnitConverterTests
{
    [Theory]
    [InlineData("mm", LengthUnit.Millimeters)]
    [InlineData("MM", LengthUnit.Millimeters)]
    [InlineData("millimeters", LengthUnit.Millimeters)]
    [InlineData("cm", LengthUnit.Centimeters)]
    [InlineData("m", LengthUnit.Meters)]
    [InlineData("ft", LengthUnit.Feet)]
    [InlineData("in", LengthUnit.Inches)]
    [InlineData(null, LengthUnit.Millimeters)]
    [InlineData("", LengthUnit.Millimeters)]
    public void ParseLengthUnit_ValidValues(string? input, LengthUnit expected)
    {
        Assert.Equal(expected, UnitConverter.ParseLengthUnit(input));
    }

    [Fact]
    public void ParseLengthUnit_Invalid_ThrowsActionableError()
    {
        var ex = Assert.Throws<ArgumentException>(() => UnitConverter.ParseLengthUnit("furlongs"));
        Assert.Contains("mm, cm, m, ft, in", ex.Message);
    }

    [Theory]
    [InlineData(304.8, LengthUnit.Millimeters, 1.0)]
    [InlineData(30.48, LengthUnit.Centimeters, 1.0)]
    [InlineData(0.3048, LengthUnit.Meters, 1.0)]
    [InlineData(12.0, LengthUnit.Inches, 1.0)]
    [InlineData(1.0, LengthUnit.Feet, 1.0)]
    public void RoundTrip_InternalFeet(double value, LengthUnit unit, double expectedFeet)
    {
        var ft = UnitConverter.ToInternalFeet(value, unit);
        Assert.Equal(expectedFeet, ft, precision: 8);
        var back = UnitConverter.FromInternalFeet(ft, unit);
        Assert.Equal(value, back, precision: 6);
    }

    [Fact]
    public void ConvertLength_MillimetersToMeters()
    {
        var meters = UnitConverter.ConvertLength(3100.0, LengthUnit.Millimeters, LengthUnit.Meters);
        Assert.Equal(3.1, meters, precision: 6);
    }

    [Fact]
    public void AreaAndAngleConversions()
    {
        Assert.Equal(1.0, UnitConverter.SqFeetToSqMeters(UnitConverter.SqMetersToSqFeet(1.0)), precision: 8);
        Assert.Equal(Math.PI, UnitConverter.DegreesToRadians(180.0), precision: 8);
        Assert.Equal(90.0, UnitConverter.RadiansToDegrees(Math.PI / 2.0), precision: 8);
    }
}
