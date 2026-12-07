using System.Collections.ObjectModel;
using System.Text;

using static TdbIO.Internal.LegacyReferenceCacheReader;

namespace TdbIO.Internal;

internal static partial class LegacyReferenceRecordReader
{
    private const uint ObjectIdentityAttribute = 1;
    private const uint CircularHollowExtrusionAttribute = 4;
    private const uint CircularExtrusionAttribute = 5;
    private const uint ISectionExtrusionAttribute = 7;
    private const uint AngleExtrusionAttribute = 8;
    private const uint RectangularExtrusionAttribute = 10;
    private const uint ChannelExtrusionAttribute = 12;
    private const uint CustomExtrusionAttribute = 14;
    private const uint ObjectNameAttribute = 29;
    private const uint PropertySetAttribute = 30;
    private const int PropertySetHeaderSize = 22;
    private const int MinimumScalarPropertySize = 17;
    private const uint ObjectMetadataAttribute = 31;
    private const uint ObjectMaterialAttribute = 33;
    private const uint GridAxisAttribute = 35;
    private const uint CalculatedGeometryAttribute = 39;
    private const uint CoordinateReferenceAttribute = 40;
    private const int CalculatedGeometryValueSize = 5 * sizeof(double) + sizeof(byte);
    private const int ObjectMaterialTailSize = 5;
    private const int ObjectNameTailSize = 96;
    private const int ObjectHistoryTextCount = 13;
    private const int ObjectHistoryFixedSize = 21;

    public static LegacyReferenceAttributesDocument ReadAttributes(byte[] data)
    {
        var labels = new Dictionary<uint, LegacyReferenceObjectLabel>();
        var ifcGlobalIds = new Dictionary<uint, string>();
        var materialNames = new Dictionary<uint, string>();
        var calculatedGeometry = new Dictionary<uint, LegacyReferenceGeometryValues>();
        var circularHollowExtrusions = new Dictionary<uint, LegacyReferenceCircularHollowExtrusion>();
        var circularExtrusions = new Dictionary<uint, LegacyReferenceCircularExtrusion>();
        var rectangularExtrusions = new Dictionary<uint, LegacyReferenceRectangularExtrusion>();
        var iSectionExtrusions = new Dictionary<uint, LegacyReferenceISectionExtrusion>();
        var angleExtrusions = new Dictionary<uint, LegacyReferenceAngleExtrusion>();
        var channelExtrusions = new Dictionary<uint, LegacyReferenceChannelExtrusion>();
        var customExtrusions = new Dictionary<uint, LegacyReferenceCustomExtrusion>();
        var coordinateReferences = new List<LegacyReferenceCoordinateReference>();
        var gridAxes = new List<LegacyReferenceGridAxis>();
        var seen = new HashSet<(uint ObjectId, uint Kind)>();
        var propertySets = new List<LegacyReferencePropertySet>();
        var propertySetIds = new HashSet<uint>();
        foreach (var (id, body, size) in ReadRecords(data))
        {
            if (size < AttributeHeaderSize) throw FormatError.At("Invalid reference cache attribute size", body - 4);
            uint objectId = Bytes.U32(data, body);
            uint kind = Bytes.U32(data, body + sizeof(uint));
            if (kind == ObjectIdentityAttribute)
            {
                string? globalId = ReadAttributeIfcGlobalId(data, body + AttributeHeaderSize, body + size);
                if (globalId is not null && !ifcGlobalIds.TryAdd(objectId, globalId))
                    throw FormatError.At("Duplicate reference cache IFC GlobalId attribute", body);
                continue;
            }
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
            if (kind == ISectionExtrusionAttribute)
            {
                var extrusion = ReadISectionExtrusion(data, body + AttributeHeaderSize, size - AttributeHeaderSize);
                if (!iSectionExtrusions.TryAdd(objectId, extrusion))
                    throw FormatError.At("Duplicate reference cache I-section extrusion attribute", body);
                continue;
            }
            if (kind == AngleExtrusionAttribute)
            {
                var extrusion = ReadAngleExtrusion(data, body + AttributeHeaderSize, size - AttributeHeaderSize);
                if (!angleExtrusions.TryAdd(objectId, extrusion))
                    throw FormatError.At("Duplicate reference cache angle extrusion attribute", body);
                continue;
            }
            if (kind == ChannelExtrusionAttribute)
            {
                var extrusion = ReadChannelExtrusion(data, body + AttributeHeaderSize, size - AttributeHeaderSize);
                if (!channelExtrusions.TryAdd(objectId, extrusion))
                    throw FormatError.At("Duplicate reference cache channel extrusion attribute", body);
                continue;
            }
            if (kind == CustomExtrusionAttribute)
            {
                var extrusion = ReadCustomExtrusion(data, body + AttributeHeaderSize, size - AttributeHeaderSize);
                if (!customExtrusions.TryAdd(objectId, extrusion))
                    throw FormatError.At("Duplicate reference cache custom extrusion attribute", body);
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
            if (kind == CoordinateReferenceAttribute)
            {
                var reference = ReadCoordinateReference(data, body + AttributeHeaderSize, body + size);
                coordinateReferences.Add(new LegacyReferenceCoordinateReference(objectId, reference));
                continue;
            }
            if (kind == GridAxisAttribute)
            {
                gridAxes.Add(ReadGridAxis(data, objectId, body + AttributeHeaderSize, body + size));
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
            new ReadOnlyDictionary<uint, string>(ifcGlobalIds), new ReadOnlyDictionary<uint, string>(materialNames),
            propertySets.AsReadOnly(),
            new ReadOnlyDictionary<uint, LegacyReferenceGeometryValues>(calculatedGeometry),
            new ReadOnlyDictionary<uint, LegacyReferenceCircularHollowExtrusion>(circularHollowExtrusions),
            new ReadOnlyDictionary<uint, LegacyReferenceCircularExtrusion>(circularExtrusions),
            new ReadOnlyDictionary<uint, LegacyReferenceRectangularExtrusion>(rectangularExtrusions),
            new ReadOnlyDictionary<uint, LegacyReferenceISectionExtrusion>(iSectionExtrusions),
            new ReadOnlyDictionary<uint, LegacyReferenceAngleExtrusion>(angleExtrusions),
            new ReadOnlyDictionary<uint, LegacyReferenceChannelExtrusion>(channelExtrusions),
            new ReadOnlyDictionary<uint, LegacyReferenceCustomExtrusion>(customExtrusions), coordinateReferences.AsReadOnly(),
            gridAxes.AsReadOnly());
    }

    private static string? ReadAttributeIfcGlobalId(byte[] data, int offset, int end)
    {
        ReadOnlySpan<byte> tag = "G\0U\0I\0D\0"u8;
        if (end - offset < sizeof(uint) + tag.Length ||
            Bytes.U32(data, offset) != tag.Length / sizeof(char) ||
            !data.AsSpan(offset + sizeof(uint), tag.Length).SequenceEqual(tag))
            return null;

        offset += sizeof(uint) + tag.Length;
        if (end - offset != sizeof(uint) + IfcGuid.EncodedLength * sizeof(char) ||
            Bytes.U32(data, offset) != IfcGuid.EncodedLength)
            throw FormatError.At("Invalid reference cache IFC GlobalId attribute length", offset);

        offset += sizeof(uint);
        Span<byte> encoded = stackalloc byte[IfcGuid.EncodedLength];
        for (int i = 0; i < encoded.Length; i++)
        {
            int digitOffset = offset + i * sizeof(char);
            ushort code = Bytes.U16(data, digitOffset);
            if (code > 127) throw FormatError.At("Invalid reference cache IFC GlobalId attribute", digitOffset);
            encoded[i] = (byte)code;
        }
        if (!IfcGuid.IsCanonical(encoded)) throw FormatError.At("Invalid reference cache IFC GlobalId attribute", offset);
        return Encoding.ASCII.GetString(encoded);
    }

    private static LegacyReferenceGridAxis ReadGridAxis(byte[] data, uint objectId, int offset, int end)
    {
        const int axisBodySize = 2 * sizeof(uint) + 6 * sizeof(double);
        string? label = ReadAttributeText(data, ref offset, end - axisBodySize);
        if (end - offset != axisBodySize) throw FormatError.At("Invalid reference cache grid axis length", offset);
        int start = offset + 2 * sizeof(uint);
        return new LegacyReferenceGridAxis(objectId, label, ReadVector(data, start),
            ReadVector(data, start + 3 * sizeof(double)));
    }

    private static TrimBimCoordinateReference ReadCoordinateReference(byte[] data, int offset, int end)
    {
        const int mapValuesSize = 6 * sizeof(double);
        const int tailSize = 4 * sizeof(double);
        int textEnd = end - tailSize;
        Bytes.Need(offset, mapValuesSize, textEnd, "Reference cache coordinate reference");
        var mapOrigin = ReadVector(data, offset);
        double abscissa = ReadCoordinateReferenceNumber(data, offset + 3 * sizeof(double));
        double ordinate = ReadCoordinateReferenceNumber(data, offset + 4 * sizeof(double));
        double scale = ReadCoordinateReferenceNumber(data, offset + 5 * sizeof(double));
        offset += mapValuesSize;
        string? name = ReadAttributeText(data, ref offset, textEnd);
        string? description = ReadAttributeText(data, ref offset, textEnd);
        string? geodeticDatum = ReadAttributeText(data, ref offset, textEnd);
        string? verticalDatum = ReadAttributeText(data, ref offset, textEnd);
        string? projection = ReadAttributeText(data, ref offset, textEnd);
        string? zone = ReadAttributeText(data, ref offset, textEnd);
        string? unit = ReadAttributeText(data, ref offset, textEnd);
        if (offset != textEnd) throw FormatError.At("Invalid reference cache coordinate reference length", offset);
        double metresPerUnit = ReadCoordinateReferenceNumber(data, offset);
        var worldOrigin = ReadVector(data, offset + sizeof(double));
        return new TrimBimCoordinateReference(worldOrigin, mapOrigin, abscissa, ordinate, scale, name, description,
            geodeticDatum, verticalDatum, projection, zone, unit, metresPerUnit);
    }

    private static double ReadCoordinateReferenceNumber(byte[] data, int offset)
    {
        double value = Bytes.F64(data, offset);
        if (!double.IsFinite(value)) throw FormatError.At("Non-finite reference cache coordinate reference", offset);
        return value;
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
