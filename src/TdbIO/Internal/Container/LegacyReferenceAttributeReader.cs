using System.Collections.ObjectModel;

namespace TdbIO.Internal;

internal static partial class LegacyReferenceCacheReader
{
    private const int AttributeHeaderSize = 8;
    private const uint CircularHollowExtrusionAttribute = 4;
    private const uint CircularExtrusionAttribute = 5;
    private const uint RectangularExtrusionAttribute = 10;
    private const int ExtrusionFrameSize = 9 * sizeof(double);
    private const uint ObjectNameAttribute = 29;
    private const uint PropertySetAttribute = 30;
    private const int PropertySetHeaderSize = 22;
    private const int MinimumScalarPropertySize = 17;
    private const uint ObjectMetadataAttribute = 31;
    private const uint ObjectMaterialAttribute = 33;
    private const uint CalculatedGeometryAttribute = 39;
    private const int CalculatedGeometryValueSize = 5 * sizeof(double) + sizeof(byte);
    private const int ObjectMaterialTailSize = 5;
    private const int ObjectNameTailSize = 96;
    private const int ObjectHistoryTextCount = 13;
    private const int ObjectHistoryFixedSize = 21;

    public static LegacyReferenceAttributesDocument ReadAttributes(byte[] data)
    {
        var labels = new Dictionary<uint, LegacyReferenceObjectLabel>();
        var materialNames = new Dictionary<uint, string>();
        var calculatedGeometry = new Dictionary<uint, LegacyReferenceGeometryValues>();
        var circularHollowExtrusions = new Dictionary<uint, LegacyReferenceCircularHollowExtrusion>();
        var circularExtrusions = new Dictionary<uint, LegacyReferenceCircularExtrusion>();
        var rectangularExtrusions = new Dictionary<uint, LegacyReferenceRectangularExtrusion>();
        var seen = new HashSet<(uint ObjectId, uint Kind)>();
        var propertySets = new List<LegacyReferencePropertySet>();
        var propertySetIds = new HashSet<uint>();
        foreach (var (id, body, size) in ReadRecords(data))
        {
            if (size < AttributeHeaderSize) throw FormatError.At("Invalid reference cache attribute size", body - 4);
            uint objectId = Bytes.U32(data, body);
            uint kind = Bytes.U32(data, body + sizeof(uint));
            if (kind is CircularHollowExtrusionAttribute or CircularExtrusionAttribute)
            {
                var (extrusion, wallThickness) = ReadCircularExtrusion(data, body + AttributeHeaderSize,
                    size - AttributeHeaderSize, hollow: kind == CircularHollowExtrusionAttribute);
                bool added = wallThickness is double thickness
                    ? circularHollowExtrusions.TryAdd(objectId, new LegacyReferenceCircularHollowExtrusion(
                        extrusion.Origin, extrusion.AxisX, extrusion.Displacement, extrusion.Radius, thickness, extrusion.ProfileName))
                    : circularExtrusions.TryAdd(objectId, extrusion);
                if (!added) throw FormatError.At("Duplicate reference cache circular extrusion attribute", body);
                continue;
            }
            if (kind == RectangularExtrusionAttribute)
            {
                var extrusion = ReadRectangularExtrusion(data, body + AttributeHeaderSize, size - AttributeHeaderSize);
                if (!rectangularExtrusions.TryAdd(objectId, extrusion))
                    throw FormatError.At("Duplicate reference cache rectangular extrusion attribute", body);
                continue;
            }
            if (kind == PropertySetAttribute)
            {
                if (!propertySetIds.Add(id)) throw FormatError.At("Duplicate reference cache property set ID", body);
                propertySets.Add(ReadPropertySet(data, id, objectId, body + AttributeHeaderSize, body + size));
                continue;
            }
            if (kind == CalculatedGeometryAttribute)
            {
                var values = ReadCalculatedGeometry(data, body + AttributeHeaderSize, size - AttributeHeaderSize);
                if (!calculatedGeometry.TryAdd(objectId, values))
                    throw FormatError.At("Duplicate reference cache calculated geometry attribute", body);
                continue;
            }

            if (kind is not (ObjectNameAttribute or ObjectMetadataAttribute or ObjectMaterialAttribute)) continue;
            if (!seen.Add((objectId, kind)))
                throw FormatError.At(kind == ObjectMaterialAttribute ? "Duplicate reference cache object material attribute"
                    : "Duplicate reference cache object label attribute", body);

            int offset = body + AttributeHeaderSize;
            int end = body + size;
            if (kind == ObjectNameAttribute)
            {
                string? name = ReadAttributeText(data, ref offset, end);
                if (end - offset != ObjectNameTailSize) throw FormatError.At("Invalid reference cache object name record length", offset);
                labels.TryAdd(objectId, new LegacyReferenceObjectLabel(name, null, null));
                continue;
            }

            if (kind == ObjectMaterialAttribute)
            {
                string? name = ReadAttributeText(data, ref offset, end);
                if (end - offset != ObjectMaterialTailSize)
                    throw FormatError.At("Invalid reference cache object material record length", offset);
                if (name != null) materialNames.Add(objectId, name);
                continue;
            }

            // The three label fields follow the saved history strings and its fixed-width fields.
            for (int i = 0; i < ObjectHistoryTextCount; i++)
                offset += sizeof(uint) + ReadAttributeTextLength(data, offset, end);
            Bytes.Need(offset, ObjectHistoryFixedSize, end, "Reference cache object history");
            offset += ObjectHistoryFixedSize;
            var label = new LegacyReferenceObjectLabel(ReadAttributeText(data, ref offset, end),
                ReadAttributeText(data, ref offset, end), ReadAttributeText(data, ref offset, end));
            if (offset != end) throw FormatError.At("Invalid reference cache object label record length", offset);
            labels[objectId] = label;
        }
        return new LegacyReferenceAttributesDocument(new ReadOnlyDictionary<uint, LegacyReferenceObjectLabel>(labels),
            new ReadOnlyDictionary<uint, string>(materialNames), propertySets.AsReadOnly(),
            new ReadOnlyDictionary<uint, LegacyReferenceGeometryValues>(calculatedGeometry),
            new ReadOnlyDictionary<uint, LegacyReferenceCircularHollowExtrusion>(circularHollowExtrusions),
            new ReadOnlyDictionary<uint, LegacyReferenceCircularExtrusion>(circularExtrusions),
            new ReadOnlyDictionary<uint, LegacyReferenceRectangularExtrusion>(rectangularExtrusions));
    }

    private static (LegacyReferenceCircularExtrusion Extrusion, double? WallThickness) ReadCircularExtrusion(
        byte[] data, int offset, int size, bool hollow)
    {
        var (origin, axisX, displacement, profileName, radiusOffset) =
            ReadExtrusionFrame(data, offset, size, hollow ? 2 * sizeof(double) : sizeof(double));
        double radius = Bytes.F64(data, radiusOffset);
        if (!double.IsFinite(radius) || radius <= 0)
            throw FormatError.At("Invalid reference cache circular profile dimensions", radiusOffset);

        var extrusion = new LegacyReferenceCircularExtrusion(origin, axisX, displacement, radius, profileName);
        if (!hollow) return (extrusion, null);
        int thicknessOffset = radiusOffset + sizeof(double);
        double thickness = Bytes.F64(data, thicknessOffset);
        if (!double.IsFinite(thickness) || thickness <= 0 || thickness >= radius)
            throw FormatError.At("Invalid reference cache circular hollow profile dimensions", thicknessOffset);
        return (extrusion, thickness);
    }

    private static LegacyReferenceRectangularExtrusion ReadRectangularExtrusion(byte[] data, int offset, int size)
    {
        var (origin, axisX, displacement, profileName, dimensionsOffset) =
            ReadExtrusionFrame(data, offset, size, 2 * sizeof(double));
        double xDimension = Bytes.F64(data, dimensionsOffset);
        double yDimension = Bytes.F64(data, dimensionsOffset + sizeof(double));
        if (!double.IsFinite(xDimension) || !double.IsFinite(yDimension) || xDimension <= 0 || yDimension <= 0)
            throw FormatError.At("Invalid reference cache rectangular profile dimensions", dimensionsOffset);
        return new LegacyReferenceRectangularExtrusion(origin, axisX, displacement, xDimension, yDimension, profileName);
    }

    private static (ModelVector3D Origin, ModelVector3D AxisX, ModelVector3D Displacement, string? ProfileName, int DimensionsOffset)
        ReadExtrusionFrame(byte[] data, int offset, int size, int dimensionsSize)
    {
        if (size < ExtrusionFrameSize + sizeof(uint) + dimensionsSize)
            throw FormatError.At("Invalid reference cache extrusion length", offset);
        var origin = ReadVector(data, offset);
        var axisX = ReadVector(data, offset + 3 * sizeof(double));
        var displacement = ReadVector(data, offset + 6 * sizeof(double));
        if (axisX == default || displacement == default)
            throw FormatError.At("Invalid reference cache extrusion frame", offset);
        int dimensionsOffset = offset + ExtrusionFrameSize;
        int end = offset + size;
        string? profileName = ReadAttributeText(data, ref dimensionsOffset, end);
        if (end - dimensionsOffset != dimensionsSize)
            throw FormatError.At("Invalid reference cache extrusion length", dimensionsOffset);
        return (origin, axisX, displacement, profileName, dimensionsOffset);
    }

    private static LegacyReferenceGeometryValues ReadCalculatedGeometry(byte[] data, int offset, int size)
    {
        if (size != CalculatedGeometryValueSize)
            throw FormatError.At("Invalid reference cache calculated geometry attribute length", offset);
        double volume = Bytes.F64(data, offset);
        double area = Bytes.F64(data, offset + sizeof(double));
        if (!double.IsFinite(volume) || !double.IsFinite(area))
            throw FormatError.At("Non-finite reference cache geometry measurement", offset);
        var center = ReadVector(data, offset + 2 * sizeof(double));
        int flagOffset = offset + 5 * sizeof(double);
        byte flag = data[flagOffset];
        if (flag > 1) throw FormatError.At("Invalid reference cache solid flag", flagOffset);
        return new LegacyReferenceGeometryValues(volume, area, center, flag == 1);
    }

    private static LegacyReferencePropertySet ReadPropertySet(byte[] data, uint id, uint objectId, int offset, int end)
    {
        Bytes.Need(offset, PropertySetHeaderSize, end, "Reference cache property set header");
        offset += PropertySetHeaderSize;
        string name = ReadAttributeText(data, ref offset, end) ?? string.Empty;
        string? description = ReadAttributeText(data, ref offset, end);
        Bytes.Need(offset, sizeof(uint), end, "Reference cache property count");
        uint count = Bytes.U32(data, offset);
        offset += sizeof(uint);
        Bytes.Need(offset, MinimumScalarPropertySize * (long)count, end, "Reference cache properties");
        var properties = new TrimBimProperty[count];
        for (int i = 0; i < properties.Length; i++)
        {
            Bytes.Need(offset, sizeof(uint), end, "Reference cache property layout");
            if (Bytes.U32(data, offset) != 1)
                throw FormatError.At("Unsupported reference cache property layout", offset);
            offset += sizeof(uint);
            string propertyName = ReadAttributeText(data, ref offset, end) ?? string.Empty;
            string? propertyDescription = ReadAttributeText(data, ref offset, end);
            Bytes.Need(offset, sizeof(uint), end, "Reference cache property kind");
            TrimBimPropertyKind kind = Bytes.U32(data, offset) switch
            {
                1 => TrimBimPropertyKind.Text,
                2 => TrimBimPropertyKind.Boolean,
                3 => TrimBimPropertyKind.Integer,
                4 => TrimBimPropertyKind.Number,
                5 => TrimBimPropertyKind.Length,
                6 => TrimBimPropertyKind.Volume,
                7 => TrimBimPropertyKind.Mass,
                8 => TrimBimPropertyKind.Area,
                9 => TrimBimPropertyKind.Angle,
                _ => throw FormatError.At("Unsupported reference cache property kind", offset),
            };
            offset += sizeof(uint);
            properties[i] = new TrimBimProperty(propertyName, kind, ReadLegacyPropertyValue(data, kind, ref offset, end))
            {
                Description = propertyDescription,
            };
        }

        if (offset != end) throw FormatError.At("Invalid reference cache property set record length", offset);
        return new LegacyReferencePropertySet(id, objectId, name, description, Array.AsReadOnly(properties));
    }

    private static object ReadLegacyPropertyValue(byte[] data, TrimBimPropertyKind kind, ref int offset, int end)
    {
        if (kind == TrimBimPropertyKind.Text) return ReadAttributeText(data, ref offset, end) ?? string.Empty;
        int width = kind switch
        {
            TrimBimPropertyKind.Boolean => sizeof(byte),
            TrimBimPropertyKind.Integer => sizeof(int),
            _ => sizeof(double),
        };
        int start = offset;
        Bytes.Need(start, width, end, "Reference cache property value");
        offset += width;
        if (kind == TrimBimPropertyKind.Boolean)
            return data[start] switch
            {
                0 => false,
                1 => true,
                _ => throw FormatError.At("Invalid reference cache boolean property", start),
            };
        if (kind == TrimBimPropertyKind.Integer) return Bytes.I32(data, start);
        double value = Bytes.F64(data, start);
        if (!double.IsFinite(value)) throw FormatError.At("Non-finite reference cache property value", start);
        return value;
    }

    private static string? ReadAttributeText(byte[] data, ref int offset, int end)
    {
        int length = ReadAttributeTextLength(data, offset, end);
        int start = offset + sizeof(uint);
        offset = start + length;
        return length == 0 ? null : Bytes.LengthDelimitedText(data, start, length, Utf16Encoding);
    }

    private static int ReadAttributeTextLength(byte[] data, int offset, int end)
    {
        Bytes.Need(offset, sizeof(uint), end, "Reference cache text length");
        long length = 2L * Bytes.U32(data, offset);
        Bytes.Need(offset + sizeof(uint), length, end, "Reference cache text");
        return (int)length;
    }
}
