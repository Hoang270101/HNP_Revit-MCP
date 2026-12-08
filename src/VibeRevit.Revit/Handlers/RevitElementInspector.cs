using System.Globalization;
using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

internal static class RevitElementInspector
{
    public static BuiltInCategory ParseCategoryOrThrow(string categoryInput)
    {
        var normalized = Phase1Helpers.NormalizeCategoryName(categoryInput);
        if (Enum.TryParse<BuiltInCategory>(normalized, ignoreCase: true, out var bic))
        {
            return bic;
        }

        throw new RevitCommandException(
            ErrorCodes.InvalidArguments,
            $"Unknown Revit category '{categoryInput}' (normalized to '{normalized}').",
            suggestion: "Use friendly names like Walls, Doors, Windows, Floors, Ceilings, Rooms, Furniture, StructuralColumns, StructuralFraming, or BuiltInCategory names like OST_Walls.");
    }

    public static string? GetVhKey(Element el)
        => el.LookupParameter("VH_Key")?.AsString();

    public static string? GetMark(Element el)
        => el.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();

    public static string? GetLevelName(Document doc, Element el)
    {
        if (el is Level lvl)
        {
            return lvl.Name;
        }

        if (el.LevelId != ElementId.InvalidElementId && doc.GetElement(el.LevelId) is Level direct)
        {
            return direct.Name;
        }

        foreach (var bip in new[]
        {
            BuiltInParameter.LEVEL_PARAM,
            BuiltInParameter.SCHEDULE_LEVEL_PARAM,
            BuiltInParameter.FAMILY_LEVEL_PARAM,
            BuiltInParameter.WALL_BASE_CONSTRAINT,
            BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM,
            BuiltInParameter.STAIRS_BASE_LEVEL_PARAM
        })
        {
            var p = el.get_Parameter(bip);
            if (p is not null && p.StorageType == StorageType.ElementId)
            {
                var id = p.AsElementId();
                if (id != ElementId.InvalidElementId && doc.GetElement(id) is Level found)
                {
                    return found.Name;
                }
            }
        }

        return null;
    }

    public static string? GetRoomLabel(Document doc, Element el)
    {
        if (el is Room selfRoom)
        {
            return FormatRoom(selfRoom);
        }

        if (el is FamilyInstance fi)
        {
            Room? r = null;
            try { r = fi.Room ?? fi.ToRoom ?? fi.FromRoom; } catch { }
            if (r is not null)
            {
                return FormatRoom(r);
            }
        }

        var pt = GetRawLocationPoint(el);
        if (pt is not null)
        {
            try
            {
                var room = doc.GetRoomAtPoint(pt);
                if (room is not null)
                {
                    return FormatRoom(room);
                }
            }
            catch
            {
                // Ignore elements outside phases/rooms.
            }
        }

        return null;
    }

    public static string FormatRoom(Room r)
    {
        var num = r.Number?.Trim() ?? "";
        var name = r.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString()?.Trim() ?? r.Name;
        return string.IsNullOrEmpty(num) ? name : $"{num} - {name}";
    }

    public static XYZ? GetRawLocationPoint(Element el)
    {
        if (el.Location is LocationPoint lp)
        {
            return lp.Point;
        }

        if (el.Location is LocationCurve lc && lc.Curve is not null)
        {
            return lc.Curve.Evaluate(0.5, normalized: true);
        }

        var bb = el.get_BoundingBox(null);
        if (bb is not null)
        {
            return (bb.Min + bb.Max) * 0.5;
        }

        return null;
    }

    public static BoundingBoxInfo? GetBoundingBoxInfo(Element el, LengthUnit unit, Transform? transform = null)
    {
        var bb = el.get_BoundingBox(null);
        if (bb is null)
        {
            return null;
        }

        if (transform is null || transform.IsIdentity)
        {
            return new BoundingBoxInfo(
                RevitUnitConverter.FromInternalXyz(bb.Min, unit),
                RevitUnitConverter.FromInternalXyz(bb.Max, unit));
        }

        var corners = new[]
        {
            new XYZ(bb.Min.X, bb.Min.Y, bb.Min.Z),
            new XYZ(bb.Max.X, bb.Min.Y, bb.Min.Z),
            new XYZ(bb.Min.X, bb.Max.Y, bb.Min.Z),
            new XYZ(bb.Max.X, bb.Max.Y, bb.Min.Z),
            new XYZ(bb.Min.X, bb.Min.Y, bb.Max.Z),
            new XYZ(bb.Max.X, bb.Min.Y, bb.Max.Z),
            new XYZ(bb.Min.X, bb.Max.Y, bb.Max.Z),
            new XYZ(bb.Max.X, bb.Max.Y, bb.Max.Z)
        }.Select(transform.OfPoint).ToArray();

        var min = new XYZ(corners.Min(p => p.X), corners.Min(p => p.Y), corners.Min(p => p.Z));
        var max = new XYZ(corners.Max(p => p.X), corners.Max(p => p.Y), corners.Max(p => p.Z));
        return new BoundingBoxInfo(
            RevitUnitConverter.FromInternalXyz(min, unit),
            RevitUnitConverter.FromInternalXyz(max, unit));
    }

    public static Element? ResolveElement(Document doc, long? elementId, string? uniqueId, string? vhKey)
    {
        if (elementId.HasValue && elementId.Value > 0)
        {
            return doc.GetElement(new ElementId(elementId.Value));
        }

        if (!string.IsNullOrWhiteSpace(uniqueId))
        {
            return doc.GetElement(uniqueId.Trim());
        }

        if (!string.IsNullOrWhiteSpace(vhKey))
        {
            var target = vhKey.Trim();
            foreach (var el in new FilteredElementCollector(doc).WhereElementIsNotElementType())
            {
                var k = GetVhKey(el);
                if (string.Equals(k, target, StringComparison.OrdinalIgnoreCase))
                {
                    return el;
                }
            }
        }

        return null;
    }

    public static QueriedElementItem BuildQueriedItem(
        Document doc,
        Element el,
        DetailLevel detail,
        LengthUnit unit,
        string? linkName = null,
        long? linkInstanceId = null,
        Transform? linkTransform = null)
    {
        if (detail == DetailLevel.Ids)
        {
            return new QueriedElementItem(
                el.Id.Value,
                el.UniqueId,
                LinkName: linkName,
                LinkInstanceId: linkInstanceId);
        }

        var typeEl = doc.GetElement(el.GetTypeId()) as ElementType;
        var levelName = GetLevelName(doc, el);
        var vhKey = GetVhKey(el);
        var mark = GetMark(el);

        if (detail == DetailLevel.Summary)
        {
            return new QueriedElementItem(
                Id: el.Id.Value,
                UniqueId: el.UniqueId,
                Name: el.Name,
                Category: el.Category?.Name,
                FamilyName: typeEl?.FamilyName,
                TypeName: typeEl?.Name,
                TypeId: typeEl?.Id.Value,
                LevelName: levelName,
                RoomName: el is Room r ? FormatRoom(r) : null,
                VhKey: vhKey,
                Mark: mark,
                LinkName: linkName,
                LinkInstanceId: linkInstanceId);
        }

        // Full detail
        var rawPt = GetRawLocationPoint(el);
        if (rawPt is not null && linkTransform is not null && !linkTransform.IsIdentity)
        {
            rawPt = linkTransform.OfPoint(rawPt);
        }

        return new QueriedElementItem(
            Id: el.Id.Value,
            UniqueId: el.UniqueId,
            Name: el.Name,
            Category: el.Category?.Name,
            FamilyName: typeEl?.FamilyName,
            TypeName: typeEl?.Name,
            TypeId: typeEl?.Id.Value,
            LevelName: levelName,
            RoomName: GetRoomLabel(doc, el),
            VhKey: vhKey,
            Mark: mark,
            LinkName: linkName,
            LinkInstanceId: linkInstanceId,
            LocationPoint: rawPt is null ? null : RevitUnitConverter.FromInternalXyz(rawPt, unit),
            BoundingBox: GetBoundingBoxInfo(el, unit, linkTransform),
            Parameters: ReadParameters(el, unit, parameterNameFilter: null, includeReadOnly: true, isTypeParam: false));
    }

    public static IReadOnlyList<ParameterValueInfo> ReadParameters(
        Element el,
        LengthUnit unit,
        HashSet<string>? parameterNameFilter,
        bool includeReadOnly,
        bool isTypeParam)
    {
        var list = new List<ParameterValueInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Parameter p in el.Parameters)
        {
            var name = p.Definition?.Name;
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            if (parameterNameFilter is not null && !parameterNameFilter.Contains(name))
            {
                continue;
            }

            if (!includeReadOnly && p.IsReadOnly)
            {
                continue;
            }

            var dedupeKey = $"{name}|{(p.IsShared ? p.GUID.ToString() : p.Id.Value.ToString())}";
            if (!seen.Add(dedupeKey))
            {
                continue;
            }

            list.Add(ReadSingleParameter(p, unit, isTypeParam));
        }

        return list.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static ParameterValueInfo ReadSingleParameter(Parameter p, LengthUnit unit, bool isTypeParam = false)
    {
        var name = p.Definition?.Name ?? "(unnamed)";
        string? unitLabel = null;
        string? groupLabel = null;
        object? value = null;
        string? display = null;

        try { display = p.AsValueString(); } catch { }

        try
        {
            var grp = p.Definition?.GetGroupTypeId();
            if (grp is not null && !grp.Empty())
            {
                groupLabel = LabelUtils.GetLabelForGroup(grp);
            }
        }
        catch { }

        switch (p.StorageType)
        {
            case StorageType.String:
                value = p.AsString();
                display ??= value as string;
                break;

            case StorageType.Integer:
                var intVal = p.AsInteger();
                value = intVal;
                display ??= intVal.ToString(CultureInfo.InvariantCulture);
                break;

            case StorageType.Double:
                var raw = p.AsDouble();
                try
                {
                    var spec = p.Definition?.GetDataType();
                    var pUnit = p.GetUnitTypeId();
                    if (spec == SpecTypeId.Length)
                    {
                        value = RevitUnitConverter.FromInternalFeetRounded(raw, unit);
                        unitLabel = UnitConverter.ToShortCode(unit);
                    }
                    else if (spec == SpecTypeId.Area)
                    {
                        value = Phase1Helpers.NormalizeZero(Math.Round(UnitUtils.ConvertFromInternalUnits(raw, UnitTypeId.SquareMeters), 4));
                        unitLabel = "m2";
                    }
                    else if (spec == SpecTypeId.Volume)
                    {
                        value = Phase1Helpers.NormalizeZero(Math.Round(UnitUtils.ConvertFromInternalUnits(raw, UnitTypeId.CubicMeters), 4));
                        unitLabel = "m3";
                    }
                    else if (pUnit is not null && !pUnit.Empty())
                    {
                        value = Phase1Helpers.NormalizeZero(Math.Round(UnitUtils.ConvertFromInternalUnits(raw, pUnit), 4));
                        unitLabel = LabelUtils.GetLabelForUnit(pUnit);
                    }
                    else
                    {
                        value = Phase1Helpers.NormalizeZero(Math.Round(raw, 6));
                    }
                }
                catch
                {
                    value = Phase1Helpers.NormalizeZero(Math.Round(raw, 6));
                }
                display ??= Convert.ToString(value, CultureInfo.InvariantCulture);
                break;

            case StorageType.ElementId:
                var eid = p.AsElementId();
                value = eid.Value;
                display ??= eid.Value.ToString(CultureInfo.InvariantCulture);
                break;

            default:
                value = null;
                break;
        }

        return new ParameterValueInfo(
            Name: name,
            StorageType: p.StorageType.ToString(),
            Value: value,
            DisplayValue: display,
            UnitLabel: unitLabel,
            Group: groupLabel,
            IsReadOnly: p.IsReadOnly,
            IsShared: p.IsShared,
            Guid: p.IsShared ? p.GUID.ToString() : null,
            IsTypeParameter: isTypeParam);
    }

    public static (bool Ok, string? OldValue, string? NewValue, string? Error) SetParameterValue(
        Parameter param,
        object? rawValue,
        LengthUnit unit)
    {
        if (param.IsReadOnly)
        {
            return (false, GetParameterText(param), null, $"Parameter '{param.Definition?.Name}' is read-only.");
        }

        var oldVal = GetParameterText(param);
        var unwrapped = UnwrapJsonValue(rawValue);

        try
        {
            switch (param.StorageType)
            {
                case StorageType.String:
                    var str = unwrapped is null ? "" : Convert.ToString(unwrapped, CultureInfo.InvariantCulture) ?? "";
                    var okStr = param.Set(str);
                    return (okStr, oldVal, GetParameterText(param), okStr ? null : "Revit Parameter.Set(string) returned false.");

                case StorageType.Integer:
                    int intVal;
                    if (unwrapped is bool b)
                    {
                        intVal = b ? 1 : 0;
                    }
                    else if (unwrapped is string bs && bool.TryParse(bs, out var parsedBool))
                    {
                        intVal = parsedBool ? 1 : 0;
                    }
                    else
                    {
                        intVal = Convert.ToInt32(unwrapped, CultureInfo.InvariantCulture);
                    }
                    var okInt = param.Set(intVal);
                    return (okInt, oldVal, GetParameterText(param), okInt ? null : "Revit Parameter.Set(int) returned false.");

                case StorageType.Double:
                    var num = Convert.ToDouble(unwrapped, CultureInfo.InvariantCulture);
                    double internalVal = num;
                    var spec = param.Definition?.GetDataType();
                    if (spec == SpecTypeId.Length)
                    {
                        internalVal = RevitUnitConverter.ToInternalFeet(num, unit);
                    }
                    else if (spec == SpecTypeId.Area)
                    {
                        internalVal = UnitUtils.ConvertToInternalUnits(num, UnitTypeId.SquareMeters);
                    }
                    else if (spec == SpecTypeId.Volume)
                    {
                        internalVal = UnitUtils.ConvertToInternalUnits(num, UnitTypeId.CubicMeters);
                    }
                    else
                    {
                        try
                        {
                            var pUnit = param.GetUnitTypeId();
                            if (pUnit is not null && !pUnit.Empty())
                            {
                                internalVal = UnitUtils.ConvertToInternalUnits(num, pUnit);
                            }
                        }
                        catch { }
                    }
                    var okDbl = param.Set(internalVal);
                    return (okDbl, oldVal, GetParameterText(param), okDbl ? null : "Revit Parameter.Set(double) returned false.");

                case StorageType.ElementId:
                    var idLong = Convert.ToInt64(unwrapped, CultureInfo.InvariantCulture);
                    var okId = param.Set(new ElementId(idLong));
                    return (okId, oldVal, GetParameterText(param), okId ? null : "Revit Parameter.Set(ElementId) returned false.");

                default:
                    return (false, oldVal, null, $"Unsupported parameter storage type '{param.StorageType}'.");
            }
        }
        catch (Exception ex)
        {
            return (false, oldVal, null, $"Failed converting/setting '{param.Definition?.Name}' ({param.StorageType}): {ex.Message}");
        }
    }

    public static string? GetParameterText(Parameter p)
    {
        try
        {
            return p.StorageType switch
            {
                StorageType.String => p.AsString(),
                StorageType.ElementId => p.AsValueString() ?? p.AsElementId().Value.ToString(CultureInfo.InvariantCulture),
                _ => p.AsValueString() ?? p.AsDouble().ToString(CultureInfo.InvariantCulture)
            };
        }
        catch
        {
            try
            {
                return p.StorageType switch
                {
                    StorageType.String => p.AsString(),
                    StorageType.Integer => p.AsInteger().ToString(CultureInfo.InvariantCulture),
                    StorageType.Double => p.AsDouble().ToString(CultureInfo.InvariantCulture),
                    StorageType.ElementId => p.AsElementId().Value.ToString(CultureInfo.InvariantCulture),
                    _ => null
                };
            }
            catch
            {
                return null;
            }
        }
    }

    public static object? UnwrapJsonValue(object? raw)
    {
        if (raw is not JsonElement je)
        {
            return raw;
        }

        return je.ValueKind switch
        {
            JsonValueKind.String => je.GetString(),
            JsonValueKind.Number => je.TryGetInt64(out var l) ? l : je.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => je.GetRawText()
        };
    }
}
