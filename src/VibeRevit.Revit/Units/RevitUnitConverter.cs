using Autodesk.Revit.DB;
using VibeRevit.Contracts;
using VibeRevit.Logic;

namespace VibeRevit.Revit.Units;

/// <summary>
/// Converts between user-selected units and Revit internal feet using Revit's ForgeTypeId / UnitUtils API.
/// </summary>
public static class RevitUnitConverter
{
    public static ForgeTypeId ToForgeUnitTypeId(LengthUnit unit) => unit switch
    {
        LengthUnit.Millimeters => UnitTypeId.Millimeters,
        LengthUnit.Centimeters => UnitTypeId.Centimeters,
        LengthUnit.Meters => UnitTypeId.Meters,
        LengthUnit.Feet => UnitTypeId.Feet,
        LengthUnit.Inches => UnitTypeId.Inches,
        _ => UnitTypeId.Millimeters
    };

    public static double ToInternalFeet(double value, LengthUnit unit)
        => UnitUtils.ConvertToInternalUnits(value, ToForgeUnitTypeId(unit));

    public static double FromInternalFeet(double internalFeet, LengthUnit unit)
        => UnitUtils.ConvertFromInternalUnits(internalFeet, ToForgeUnitTypeId(unit));

    public static double FromInternalFeetRounded(double internalFeet, LengthUnit unit, int decimals = 3)
        => Phase1Helpers.NormalizeZero(Math.Round(FromInternalFeet(internalFeet, unit), decimals));

    public static XYZ ToInternalXyz(double x, double y, double z, LengthUnit unit)
    {
        var unitId = ToForgeUnitTypeId(unit);
        return new XYZ(
            UnitUtils.ConvertToInternalUnits(x, unitId),
            UnitUtils.ConvertToInternalUnits(y, unitId),
            UnitUtils.ConvertToInternalUnits(z, unitId));
    }

    public static Point3D FromInternalXyz(XYZ point, LengthUnit unit, int decimals = 3)
    {
        var unitId = ToForgeUnitTypeId(unit);
        return new Point3D(
            Phase1Helpers.NormalizeZero(Math.Round(UnitUtils.ConvertFromInternalUnits(point.X, unitId), decimals)),
            Phase1Helpers.NormalizeZero(Math.Round(UnitUtils.ConvertFromInternalUnits(point.Y, unitId), decimals)),
            Phase1Helpers.NormalizeZero(Math.Round(UnitUtils.ConvertFromInternalUnits(point.Z, unitId), decimals)));
    }

    public static string GetDocumentLengthUnitLabel(Document doc)
    {
        try
        {
            var unitId = doc.GetUnits().GetFormatOptions(SpecTypeId.Length).GetUnitTypeId();
            return LabelUtils.GetLabelForUnit(unitId);
        }
        catch
        {
            return "unknown";
        }
    }

    public static LengthUnit ParseOrDefault(string? unitSystem)
        => UnitConverter.ParseLengthUnit(unitSystem);
}
