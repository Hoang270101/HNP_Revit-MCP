using VibeRevit.Contracts;

namespace VibeRevit.Logic;

/// <summary>
/// Pure .NET unit math and unit-string parsing (no Revit API dependency).
/// Inside Revit handlers, RevitUnitConverter uses Autodesk.Revit.DB.UnitUtils + ForgeTypeId.
/// </summary>
public static class UnitConverter
{
    public const double MmPerFoot = 304.8;
    public const double CmPerFoot = 30.48;
    public const double MetersPerFoot = 0.3048;
    public const double InchesPerFoot = 12.0;
    public const double SqMetersPerSqFoot = 0.09290304;
    public const double CubicMetersPerCubicFoot = 0.028316846592;

    public static LengthUnit ParseLengthUnit(string? unit)
    {
        if (string.IsNullOrWhiteSpace(unit))
        {
            return LengthUnit.Millimeters;
        }

        return unit.Trim().ToLowerInvariant() switch
        {
            "mm" or "millimeter" or "millimeters" or "millimetre" or "millimetres" => LengthUnit.Millimeters,
            "cm" or "centimeter" or "centimeters" or "centimetre" or "centimetres" => LengthUnit.Centimeters,
            "m" or "meter" or "meters" or "metre" or "metres" => LengthUnit.Meters,
            "ft" or "foot" or "feet" => LengthUnit.Feet,
            "in" or "inch" or "inches" => LengthUnit.Inches,
            _ => throw new ArgumentException(
                $"Unsupported length unit '{unit}'. Supported values: mm, cm, m, ft, in.", nameof(unit))
        };
    }

    public static string ToShortCode(LengthUnit unit) => unit switch
    {
        LengthUnit.Millimeters => "mm",
        LengthUnit.Centimeters => "cm",
        LengthUnit.Meters => "m",
        LengthUnit.Feet => "ft",
        LengthUnit.Inches => "in",
        _ => "mm"
    };

    public static double ToInternalFeet(double value, LengthUnit unit) => unit switch
    {
        LengthUnit.Millimeters => value / MmPerFoot,
        LengthUnit.Centimeters => value / CmPerFoot,
        LengthUnit.Meters => value / MetersPerFoot,
        LengthUnit.Feet => value,
        LengthUnit.Inches => value / InchesPerFoot,
        _ => value / MmPerFoot
    };

    public static double FromInternalFeet(double feet, LengthUnit unit) => unit switch
    {
        LengthUnit.Millimeters => feet * MmPerFoot,
        LengthUnit.Centimeters => feet * CmPerFoot,
        LengthUnit.Meters => feet * MetersPerFoot,
        LengthUnit.Feet => feet,
        LengthUnit.Inches => feet * InchesPerFoot,
        _ => feet * MmPerFoot
    };

    public static double ConvertLength(double value, LengthUnit from, LengthUnit to)
        => from == to ? value : FromInternalFeet(ToInternalFeet(value, from), to);

    public static double SqFeetToSqMeters(double sqFeet) => sqFeet * SqMetersPerSqFoot;
    public static double SqMetersToSqFeet(double sqMeters) => sqMeters / SqMetersPerSqFoot;
    public static double CubicFeetToCubicMeters(double cuFeet) => cuFeet * CubicMetersPerCubicFoot;
    public static double DegreesToRadians(double deg) => deg * (Math.PI / 180.0);
    public static double RadiansToDegrees(double rad) => rad * (180.0 / Math.PI);
}
