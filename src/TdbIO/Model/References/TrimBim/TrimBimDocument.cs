using TdbIO.Internal;

namespace TdbIO;

/// <summary>A TRB8 TrimBIM cache file with stored source objects, relationships and polygon meshes.</summary>
public sealed partial class TrimBimDocument : TdbDocument
{
    private const int HeaderSize = 8;
    private const int GuidSize = 16;
    private const int PlacementSize = 64;
    private const int RelationSize = 12;
    private readonly long _objectVectorsOffset;
    private readonly int _objectGuidOffset;

    private TrimBimDocument(byte[] payload, long objectVectorsOffset, int objectGuidOffset, int objectGuidCount)
        : base(TdbFileKind.TrimBim, [])
    {
        Payload = payload;
        _objectVectorsOffset = objectVectorsOffset;
        _objectGuidOffset = objectGuidOffset;
        ObjectGuidCount = objectGuidCount;
    }

    /// <summary>The file bytes, including its cached geometry and other model data.</summary>
    public ReadOnlyMemory<byte> Payload { get; }

    /// <summary>The number of GUIDs in the stored source object vector.</summary>
    public int ObjectGuidCount { get; }

    /// <summary>Enumerates the source object GUIDs in vector order.</summary>
    public IEnumerable<Guid> ReadObjectGuids()
    {
        for (int index = 0; index < ObjectGuidCount; index++)
            yield return ReadObjectGuid(index);
    }

    /// <summary>Enumerates the object placements in their stored order.</summary>
    /// <exception cref="InvalidDataException">The placement vector or a stored placement is invalid.</exception>
    public IEnumerable<TrimBimObjectPlacement> ReadObjectPlacements()
    {
        var (offset, count) = ReadObjectVector(index: 0, PlacementSize);
        for (int index = 0; index < count; index++)
            yield return ReadPlacement(offset + (long)index * PlacementSize, index);
    }

    /// <summary>Enumerates the relationships in their stored order.</summary>
    /// <exception cref="InvalidDataException">A vector or relationship endpoint is invalid.</exception>
    public IEnumerable<TrimBimObjectRelation> ReadObjectRelations()
    {
        var (_, placements) = ReadObjectVector(index: 0, PlacementSize);
        var (offset, count) = ReadObjectVector(index: 1, RelationSize);
        for (int index = 0; index < count; index++)
            yield return ReadRelation(offset + (long)index * RelationSize, placements);
    }

    /// <summary>Resolves the hierarchy and spatial parents in the source object vector.</summary>
    /// <exception cref="InvalidDataException">A vector or relationship endpoint is invalid.</exception>
    public TrimBimObjectHierarchy ReadObjectHierarchy()
    {
        var (_, count) = ReadObjectVector(index: 0, PlacementSize);
        return TrimBimObjectHierarchy.Resolve(ReadObjectRelations(), (int)count);
    }

    private (long Offset, uint Count) ReadObjectVector(int index, int width)
        => ReadOffsetVector(_objectVectorsOffset, index, width);

    private (long Offset, uint Count) ReadOffsetVector(long vectors, int index, int width)
    {
        var bytes = Payload.Span;
        long target = FollowOffset(bytes, vectors + sizeof(uint) * (1 + index));
        return (target + sizeof(uint), ReadVectorCount(bytes, target, width));
    }

    private Guid ReadObjectGuid(int index) => new(Payload.Span.Slice(_objectGuidOffset + index * GuidSize, GuidSize));

    private TrimBimObjectPlacement ReadPlacement(long offset, int index)
    {
        var bytes = Payload.Span;
        Guid? guid = null;
        if (Bytes.I32(bytes, offset) == 0)
        {
            uint guidIndex = Bytes.U32(bytes, offset + 4);
            if (guidIndex >= ObjectGuidCount)
                throw FormatError.At("TrimBIM object GUID index is outside the vector", offset + 4);
            guid = ReadObjectGuid((int)guidIndex);
        }

        return new TrimBimObjectPlacement(index, guid, ReadDoubleVector(bytes, offset + 16),
            ReadFloatVector(bytes, offset + 40), ReadFloatVector(bytes, offset + 52));
    }

    private TrimBimObjectRelation ReadRelation(long offset, uint placementCount)
    {
        var bytes = Payload.Span;
        uint parent = Bytes.U32(bytes, offset);
        uint child = Bytes.U32(bytes, offset + 4);
        if (parent >= placementCount || child >= placementCount)
            throw FormatError.At("TrimBIM relationship index is outside the placement vector",
                parent >= placementCount ? offset : offset + 4);
        return new TrimBimObjectRelation((int)parent, (int)child, Bytes.I32(bytes, offset + 8));
    }

    private static ModelVector3D ReadDoubleVector(ReadOnlySpan<byte> bytes, long offset)
    {
        var vector = new ModelVector3D(Bytes.F64(bytes, offset), Bytes.F64(bytes, offset + 8), Bytes.F64(bytes, offset + 16));
        ValidateVector(vector, offset);
        return vector;
    }

    private static ModelVector3D ReadFloatVector(ReadOnlySpan<byte> bytes, long offset)
    {
        var vector = new ModelVector3D(Bytes.F32(bytes, offset), Bytes.F32(bytes, offset + 4), Bytes.F32(bytes, offset + 8));
        ValidateVector(vector, offset);
        return vector;
    }

    private static void ValidateVector(ModelVector3D vector, long offset)
    {
        if (!double.IsFinite(vector.X) || !double.IsFinite(vector.Y) || !double.IsFinite(vector.Z))
            throw FormatError.At("Non-finite TrimBIM coordinate", offset);
    }

    internal static bool HasHeader(ReadOnlySpan<byte> head) =>
        head.Length >= HeaderSize && head.Slice(4, 4).SequenceEqual("TRB8"u8) &&
        Bytes.U32(head, 0) is >= HeaderSize and <= int.MaxValue;

    internal static TrimBimDocument Create(byte[] payload)
    {
        ReadOnlySpan<byte> bytes = payload;
        long root = FollowOffset(bytes, 0);
        long objectField = ReadTableField(bytes, root, 0) ?? throw FormatError.At("Missing TrimBIM object vectors", root);
        long outer = FollowOffset(bytes, objectField);
        const int guidVectorIndex = 2;
        uint entryCount = ReadVectorCount(bytes, outer, sizeof(uint));
        if (entryCount <= guidVectorIndex)
            throw FormatError.At("Missing TrimBIM object GUID vector", outer);

        long vector = FollowOffset(bytes, outer + sizeof(uint) * (1 + guidVectorIndex));
        uint guidCount = ReadVectorCount(bytes, vector, GuidSize);
        return new TrimBimDocument(payload, outer, (int)(vector + sizeof(uint)), (int)guidCount);
    }

    private static long? ReadTableField(ReadOnlySpan<byte> bytes, long table, int index, int width = sizeof(uint))
    {
        int vtableOffset = Bytes.I32(bytes, table);
        long vtable = table - vtableOffset;
        int vtableSize = Bytes.U16(bytes, vtable);
        int tableSize = Bytes.U16(bytes, vtable + 2);
        if (vtableOffset == 0 || vtable < HeaderSize || vtableSize < 4 || (vtableSize & 1) != 0 || tableSize < 4)
            throw FormatError.At("Invalid TrimBIM table", table);
        Bytes.Need(vtable, vtableSize, bytes.Length, "TrimBIM vtable");
        Bytes.Need(table, tableSize, bytes.Length, "TrimBIM table");
        int entry = sizeof(ushort) * (2 + index);
        if (entry >= vtableSize) return null;
        int offset = Bytes.U16(bytes, vtable + entry);
        if (offset == 0) return null;
        if (offset < sizeof(int) || offset > tableSize - width)
            throw FormatError.At("Invalid TrimBIM table field", vtable + entry);
        return table + offset;
    }

    private static long FollowOffset(ReadOnlySpan<byte> bytes, long field)
    {
        uint displacement = Bytes.U32(bytes, field);
        if (displacement < (field == 0 ? HeaderSize : sizeof(uint)))
            throw FormatError.At("Invalid TrimBIM offset", field);
        return field + displacement;
    }

    private static uint ReadVectorCount(ReadOnlySpan<byte> bytes, long vector, int width)
    {
        uint count = Bytes.U32(bytes, vector);
        Bytes.Need(vector + sizeof(uint), (long)count * width, bytes.Length, "TrimBIM vector");
        return count;
    }
}
