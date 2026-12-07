namespace TdbIO.Internal;

internal static class LegacyReferenceCacheReader
{
    internal const int RecordHeaderSize = 8;
    internal const int LayerFixedSize = 8;
    internal const int MaterialSize = 29;
    internal const int InstanceSize = 120;
    internal const int RelationSize = 12;
    internal const int ObjectGeometryKeyCountOffset = 60;
    internal const int ObjectFixedSize = ObjectGeometryKeyCountOffset + sizeof(uint);
    internal const int AttributeHeaderSize = 8;
    internal const int DrawableLinkSize = 3 * sizeof(uint);
    internal const int SolidRecordHeaderSize = 3 * sizeof(uint);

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

    internal static IEnumerable<(uint Id, int Body, int Size)> ReadRecords(byte[] data)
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
}
