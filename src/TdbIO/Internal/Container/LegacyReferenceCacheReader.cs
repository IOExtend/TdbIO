using System.Collections.ObjectModel;
using System.Text;

namespace TdbIO.Internal;

internal static partial class LegacyReferenceCacheReader
{
    private const int RecordHeaderSize = 8;
    private const int LayerFixedSize = 8;
    private const int MaterialSize = 29;
    private const int InstanceSize = 120;
    private const int RelationSize = 12;
    private const int ObjectGeometryKeyCountOffset = 60;
    private const int ObjectFixedSize = ObjectGeometryKeyCountOffset + sizeof(uint);
    private const int IfcIdentitySize = 96;
    private const int IdentityTagSize = 3 * sizeof(uint);
    private const int ExtendedObjectGeometrySize = 256;
    private static readonly Encoding Utf16Encoding = new UnicodeEncoding(false, false, true);

    public static TdbFileKind KindFromName(string? fileName)
    {
        string? name = Path.GetFileName(fileName);
        if (string.Equals(name, "layers.tsfodat", StringComparison.OrdinalIgnoreCase)) return TdbFileKind.LegacyReferenceLayers;
        if (string.Equals(name, "materials.tsfodat", StringComparison.OrdinalIgnoreCase)) return TdbFileKind.LegacyReferenceMaterials;
        if (string.Equals(name, "instances.tsfodat", StringComparison.OrdinalIgnoreCase)) return TdbFileKind.LegacyReferenceInstances;
        if (string.Equals(name, "definitions.tsfodat", StringComparison.OrdinalIgnoreCase)) return TdbFileKind.LegacyReferenceDefinitions;
        if (string.Equals(name, "textures.tsfodat", StringComparison.OrdinalIgnoreCase)) return TdbFileKind.LegacyReferenceTextures;
        if (string.Equals(name, "foreignobjects.tsfodat", StringComparison.OrdinalIgnoreCase)) return TdbFileKind.LegacyReferenceObjects;
        if (string.Equals(name, "hierarchy.tsfodat", StringComparison.OrdinalIgnoreCase)) return TdbFileKind.LegacyReferenceHierarchy;
        if (string.Equals(name, "attributes.tsfodat", StringComparison.OrdinalIgnoreCase)) return TdbFileKind.LegacyReferenceAttributes;
        if (string.Equals(name, "objects.tsfodat", StringComparison.OrdinalIgnoreCase)) return TdbFileKind.LegacyReferenceDrawables;
        if (string.Equals(name, "zkit.tsfodat", StringComparison.OrdinalIgnoreCase)) return TdbFileKind.LegacyReferenceZKit;
        if (string.Equals(name, "info.tsfodat", StringComparison.OrdinalIgnoreCase)) return TdbFileKind.LegacyReferenceInfo;
        if (string.Equals(name, "solids.tsfodat", StringComparison.OrdinalIgnoreCase)) return TdbFileKind.LegacyReferenceSolids;
        return TdbFileKind.Unknown;
    }

    public static bool HasRecordHeader(ReadOnlySpan<byte> head, TdbFileKind kind)
    {
        if (head.Length < RecordHeaderSize) return false;
        uint size = Bytes.U32(head, 4);
        if (head.Length < KindDetector.PeekLength && size > head.Length - RecordHeaderSize) return false;
        return kind switch
        {
            TdbFileKind.LegacyReferenceLayers => head.Length >= RecordHeaderSize + sizeof(uint)
                && size == LayerFixedSize + 2L * Bytes.U32(head, RecordHeaderSize),
            TdbFileKind.LegacyReferenceMaterials => size == MaterialSize,
            TdbFileKind.LegacyReferenceInstances => size == InstanceSize,
            TdbFileKind.LegacyReferenceDefinitions => head.Length >= 16 && size >= 8 && Bytes.U32(head, 12) <= size - 8,
            TdbFileKind.LegacyReferenceTextures => head.Length >= 16 && size >= 8 && Bytes.U32(head, 12) == size - 8,
            TdbFileKind.LegacyReferenceObjects => head.Length >= RecordHeaderSize + ObjectFixedSize
                && ObjectFixedSize + sizeof(uint) * (long)Bytes.U32(head, RecordHeaderSize + ObjectGeometryKeyCountOffset) <= size,
            TdbFileKind.LegacyReferenceHierarchy => size == RelationSize,
            TdbFileKind.LegacyReferenceAttributes => size >= AttributeHeaderSize,
            TdbFileKind.LegacyReferenceDrawables => size == DrawableLinkSize,
            TdbFileKind.LegacyReferenceZKit or TdbFileKind.LegacyReferenceInfo => size >= sizeof(uint),
            TdbFileKind.LegacyReferenceSolids => head.Length >= RecordHeaderSize + SolidRecordHeaderSize
                && size >= SolidRecordHeaderSize && Bytes.U32(head, RecordHeaderSize + 8) == size - SolidRecordHeaderSize,
            _ => false,
        };
    }

    public static LegacyReferenceLayersDocument ReadLayers(byte[] data)
    {
        var layers = new List<LegacyReferenceLayer>();
        var ids = new HashSet<uint>();
        foreach (var (id, body, size) in ReadRecords(data))
        {
            if (size < LayerFixedSize || size != LayerFixedSize + 2L * Bytes.U32(data, body))
                throw FormatError.At("Invalid reference cache layer name length", body);
            if (!ids.Add(id)) throw FormatError.At("Duplicate reference cache layer ID", body - RecordHeaderSize);
            string name = Bytes.LengthDelimitedText(data, body + 4, size - LayerFixedSize, Utf16Encoding);
            layers.Add(new LegacyReferenceLayer(id, name, Bytes.U32(data, body + size - 4)));
        }
        return new LegacyReferenceLayersDocument(layers.AsReadOnly());
    }

    public static LegacyReferenceMaterialsDocument ReadMaterials(byte[] data)
    {
        var materials = new List<LegacyReferenceMaterial>();
        var ids = new HashSet<uint>();
        foreach (var (id, body, size) in ReadRecords(data))
        {
            if (size != MaterialSize) throw FormatError.At("Invalid reference cache material size", body - 4);
            if (!ids.Add(id)) throw FormatError.At("Duplicate reference cache material ID", body - RecordHeaderSize);
            int texture = Bytes.I32(data, body + 13);
            if (texture < -1) throw FormatError.At("Invalid reference cache material texture ID", body + 13);
            materials.Add(new LegacyReferenceMaterial(id, new TrimBimColor(data[body], data[body + 1],
                data[body + 2], data[body + 3])) { TextureId = texture == -1 ? null : (uint)texture });
        }
        return new LegacyReferenceMaterialsDocument(materials.AsReadOnly());
    }

    public static LegacyReferenceInstancesDocument ReadInstances(byte[] data)
    {
        var instances = new List<LegacyReferenceInstance>();
        foreach (var (definition, body, size) in ReadRecords(data))
        {
            if (size != InstanceSize) throw FormatError.At("Invalid reference cache instance size", body - 4);
            instances.Add(new LegacyReferenceInstance(definition, Bytes.U32(data, body), Bytes.U32(data, body + 4),
                Bytes.U32(data, body + 8), ReadVector(data, body + 12), ReadVector(data, body + 36),
                ReadVector(data, body + 60), ReadVector(data, body + 84)));
        }
        return new LegacyReferenceInstancesDocument(instances.AsReadOnly());
    }

    public static LegacyReferenceObjectsDocument ReadObjects(byte[] data)
    {
        var objects = new List<LegacyReferenceObject>();
        var orientedBounds = new Dictionary<uint, LegacyReferenceOrientedBounds>();
        var measurements = new Dictionary<uint, LegacyReferenceObjectMeasurements>();
        var diagonalBounds = new Dictionary<uint, LegacyReferenceDiagonalBounds>();
        var ids = new HashSet<uint>();
        foreach (var (id, body, size) in ReadRecords(data))
        {
            if (size < ObjectFixedSize) throw FormatError.At("Invalid reference cache object size", body - 4);
            if (!ids.Add(id)) throw FormatError.At("Duplicate reference cache object ID", body - RecordHeaderSize);

            int countOffset = body + ObjectGeometryKeyCountOffset;
            long identity = (long)body + ObjectFixedSize + sizeof(uint) * (long)Bytes.U32(data, countOffset);
            int end = body + size;
            if (identity > end) throw FormatError.At("Invalid reference cache object geometry key count", countOffset);
            int identityOffset = (int)identity;
            string? ifcGlobalId = ReadObjectIfcGlobalId(data, identityOffset, end);
            string? ifcTypeName = ifcGlobalId != null && Bytes.U32(data, body + 52) == 2
                ? ReadIfcTypeName(Bytes.U32(data, body + 56)) : null;
            if (ObjectGeometryBlockOffset(data, identityOffset, end) is int geometryOffset)
            {
                if (ReadObjectOrientedBounds(data, end) is { } bounds)
                    orientedBounds.Add(id, bounds);
                if (end - geometryOffset == ExtendedObjectGeometrySize)
                {
                    var center = ReadVectorComponents(data, geometryOffset + 108);
                    if (IsFinite(center))
                    {
                        if (ReadObjectMeasurements(data, geometryOffset, center) is { } saved)
                            measurements.Add(id, saved);
                        if (ReadDiagonalBounds(data, geometryOffset, center) is { } diagonal)
                            diagonalBounds.Add(id, diagonal);
                    }
                }
            }
            objects.Add(new LegacyReferenceObject(id, ifcGlobalId)
            {
                IfcTypeName = ifcTypeName,
                IsIfcProject = ifcTypeName == "IFCPROJECT",
                StoreyElevation = ifcTypeName == "IFCBUILDINGSTOREY" ? ReadStoreyElevation(data, identityOffset, end) : null,
            });
        }
        return new LegacyReferenceObjectsDocument(objects.AsReadOnly(),
            new ReadOnlyDictionary<uint, LegacyReferenceOrientedBounds>(orientedBounds),
            new ReadOnlyDictionary<uint, LegacyReferenceObjectMeasurements>(measurements),
            new ReadOnlyDictionary<uint, LegacyReferenceDiagonalBounds>(diagonalBounds));
    }

    public static LegacyReferenceHierarchyDocument ReadHierarchy(byte[] data)
    {
        var relations = new List<LegacyReferenceRelation>();
        var ids = new HashSet<uint>();
        foreach (var (id, body, size) in ReadRecords(data))
        {
            if (size != RelationSize) throw FormatError.At("Invalid reference cache relationship size", body - 4);
            if (!ids.Add(id)) throw FormatError.At("Duplicate reference cache relationship ID", body - RecordHeaderSize);
            relations.Add(new LegacyReferenceRelation(id, Bytes.U32(data, body + 4), Bytes.U32(data, body + 8),
                Bytes.U32(data, body)));
        }
        return new LegacyReferenceHierarchyDocument(relations.AsReadOnly());
    }

    private static string? ReadObjectIfcGlobalId(byte[] data, int identity, int end)
    {
        if (end - identity < IdentityTagSize || Bytes.U32(data, identity) != IfcIdentitySize
            || Bytes.U32(data, identity + 4) != 2 || Bytes.U32(data, identity + 8) != 0)
            return null;

        Bytes.Need(identity, IfcIdentitySize, end, "Reference cache IFC identity");
        int offset = identity + IdentityTagSize;
        var encoded = data.AsSpan(offset, IfcGuid.EncodedLength);
        if (!IfcGuid.IsCanonical(encoded) || data[offset + IfcGuid.EncodedLength] != 0)
            throw FormatError.At("Invalid reference cache object IFC GlobalId", offset);
        return Encoding.ASCII.GetString(encoded);
    }

    private static double? ReadStoreyElevation(byte[] data, int identity, int end)
    {
        const int storeyPlacementSize = 132;
        int placement = identity + IfcIdentitySize;
        if (end - placement != storeyPlacementSize) return null;

        // The saved origin is already in metres. An identity frame is also used for a missing placement.
        var origin = ReadVector(data, placement + 8);
        var axisX = ReadVector(data, placement + 32);
        var axisZ = ReadVector(data, placement + 56);
        return origin == default && axisX == new ModelVector3D(1, 0, 0) && axisZ == new ModelVector3D(0, 0, 1)
            ? null : origin.Z;
    }

    private static int? ObjectGeometryBlockOffset(byte[] data, int identity, int end)
    {
        const int shortBlockSize = 132;
        int size = end - identity - IfcIdentitySize;
        if (size is not (shortBlockSize or ExtendedObjectGeometrySize) || Bytes.U32(data, identity) != IfcIdentitySize ||
            Bytes.U32(data, identity + 4) is not (1 or 2))
            return null;
        int block = identity + IfcIdentitySize;
        if (size == shortBlockSize ? Bytes.U32(data, block + 4) != 0 :
            Bytes.U32(data, block + 4) != 124 || Bytes.U32(data, block + 8) != 2)
            return null;
        return block;
    }

    private static LegacyReferenceObjectMeasurements? ReadObjectMeasurements(byte[] data, int block, ModelVector3D center)
    {
        double volume = Bytes.F64(data, block + 12);
        var centroid = ReadVectorComponents(data, block + 20);
        return double.IsFinite(volume) && volume >= 0 && IsFinite(centroid)
            ? new LegacyReferenceObjectMeasurements(volume, centroid, center) : null;
    }

    private static LegacyReferenceDiagonalBounds? ReadDiagonalBounds(byte[] data, int block, ModelVector3D center)
    {
        Span<double> offsets = stackalloc double[8];
        for (int index = 0; index < offsets.Length; index++)
        {
            double offset = Bytes.F64(data, block + 44 + index * sizeof(double));
            if (!double.IsFinite(offset)) return null;
            offsets[index] = offset;
        }
        return new LegacyReferenceDiagonalBounds(center, offsets[0], offsets[1], offsets[2], offsets[3],
            offsets[4], offsets[5], offsets[6], offsets[7]);
    }

    private static LegacyReferenceOrientedBounds? ReadObjectOrientedBounds(byte[] data, int end)
    {
        // Both layouts end with the same frame, interleaved limits and a trailing row value.
        const int frameAndBoundsSize = 124;
        int offset = end - frameAndBoundsSize;
        var origin = ReadVectorComponents(data, offset);
        var axisX = ReadVectorComponents(data, offset + 24);
        var axisZ = ReadVectorComponents(data, offset + 48);
        int limits = offset + 72;
        var minimum = new ModelVector3D(Bytes.F64(data, limits), Bytes.F64(data, limits + 16), Bytes.F64(data, limits + 32));
        var maximum = new ModelVector3D(Bytes.F64(data, limits + 8), Bytes.F64(data, limits + 24), Bytes.F64(data, limits + 40));
        if (minimum == default && maximum == default)
            return null;

        var bounds = new LegacyReferenceOrientedBounds(origin, axisX, axisZ, minimum, maximum);
        var dimensions = bounds.Size;
        const double directionTolerance = 1e-6;
        // Malformed optional bounds must leave the foreign object and its geometry available.
        if (!IsFinite(origin) || !IsFinite(dimensions) || dimensions.X < 0 || dimensions.Y < 0 || dimensions.Z < 0 ||
            !IsUnit(axisX) || !IsUnit(axisZ) || Math.Abs(axisX.Dot(axisZ)) > directionTolerance)
            return null;
        return bounds;

        static bool IsUnit(ModelVector3D vector) => Math.Abs(vector.Dot(vector) - 1) <= directionTolerance;
    }

    private static string? ReadIfcTypeName(uint code) => code switch
    {
        2 => "IFCANNOTATION",
        5 => "IFCBEAM",
        9 => "IFCREINFORCINGBAR",
        10 => "IFCREINFORCINGMESH",
        13 => "IFCBUILDINGELEMENTPROXY",
        14 => "IFCCOLUMN",
        16 => "IFCCURTAINWALL",
        17 => "IFCDOOR",
        19 => "IFCMEMBER",
        21 => "IFCPLATE",
        26 => "IFCSLAB",
        27 => "IFCSTAIR",
        29 => "IFCWALL",
        31 => "IFCWINDOW",
        36 => "IFCENERGYCONVERSIONDEVICE",
        39 => "IFCFLOWFITTING",
        41 => "IFCFLOWSEGMENT",
        43 => "IFCFLOWTERMINAL",
        46 => "IFCELEMENTASSEMBLY",
        60 => "IFCFURNISHINGELEMENT",
        61 => "IFCTRANSPORTELEMENT",
        63 => "IFCGRID",
        65 => "IFCDISTRIBUTIONPORT",
        68 => "IFCBUILDING",
        69 => "IFCBUILDINGSTOREY",
        70 => "IFCSITE",
        71 => "IFCSPACE",
        91 => "IFCPROJECT",
        92 => "IFCGROUP",
        93 => "IFCSYSTEM",
        190 => "IFCBUILDINGSYSTEM",
        _ => null,
    };

    private static IEnumerable<(uint Id, int Body, int Size)> ReadRecords(byte[] data)
    {
        int offset = 0;
        while (offset < data.Length)
        {
            Bytes.Need(offset, RecordHeaderSize, data.Length, "Reference cache record header");
            uint id = Bytes.U32(data, offset), size = Bytes.U32(data, offset + 4);
            int body = offset + RecordHeaderSize;
            Bytes.Need(body, size, data.Length, "Reference cache record");
            yield return (id, body, (int)size);
            offset = body + (int)size;
        }
    }

    private static ModelVector3D ReadVector(byte[] data, int offset)
    {
        var vector = ReadVectorComponents(data, offset);
        if (!IsFinite(vector))
            throw FormatError.At("Non-finite reference cache coordinate", offset);
        return vector;
    }

    private static ModelVector3D ReadVectorComponents(byte[] data, int offset) =>
        new(Bytes.F64(data, offset), Bytes.F64(data, offset + 8), Bytes.F64(data, offset + 16));

    private static bool IsFinite(ModelVector3D vector) =>
        double.IsFinite(vector.X) && double.IsFinite(vector.Y) && double.IsFinite(vector.Z);
}
