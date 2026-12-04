using TdbIO.Internal;

namespace TdbIO;

/// <summary>A TRB8 TrimBIM cache file with its stored source object GUIDs.</summary>
public sealed class TrimBimDocument : TdbDocument
{
    private const int HeaderSize = 8;
    private const int GuidSize = 16;
    private readonly int _objectGuidOffset;

    private TrimBimDocument(byte[] payload, int objectGuidOffset, int objectGuidCount)
        : base(TdbFileKind.TrimBim, [])
    {
        Payload = payload;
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
            yield return new Guid(Payload.Span.Slice(_objectGuidOffset + index * GuidSize, GuidSize));
    }

    internal static bool HasHeader(ReadOnlySpan<byte> head) =>
        head.Length >= HeaderSize && head.Slice(4, 4).SequenceEqual("TRB8"u8) &&
        Bytes.U32(head, 0) is >= HeaderSize and <= int.MaxValue;

    internal static TrimBimDocument Create(byte[] payload)
    {
        ReadOnlySpan<byte> bytes = payload;
        long root = FollowOffset(bytes, 0);
        int vtableOffset = Bytes.I32(bytes, root);
        long vtable = root - vtableOffset;
        int vtableSize = Bytes.U16(bytes, vtable);
        int rootSize = Bytes.U16(bytes, vtable + 2);
        if (vtableOffset == 0 || vtable < HeaderSize || vtableSize < 6 || (vtableSize & 1) != 0 || rootSize < 8)
            throw FormatError.At("Invalid TrimBIM root table", root);
        Bytes.Need(vtable, vtableSize, bytes.Length, "TrimBIM vtable");
        Bytes.Need(root, rootSize, bytes.Length, "TrimBIM root table");

        int firstField = Bytes.U16(bytes, vtable + 4);
        if (firstField < 4 || firstField > rootSize - 4)
            throw FormatError.At("Invalid TrimBIM root vector field", vtable + 4);
        long outer = FollowOffset(bytes, root + firstField);
        const int guidVectorIndex = 2;
        uint entryCount = ReadVectorCount(bytes, outer, sizeof(uint));
        if (entryCount <= guidVectorIndex)
            throw FormatError.At("Missing TrimBIM object GUID vector", outer);

        long vector = FollowOffset(bytes, outer + sizeof(uint) * (1 + guidVectorIndex));
        uint guidCount = ReadVectorCount(bytes, vector, GuidSize);
        return new TrimBimDocument(payload, (int)(vector + sizeof(uint)), (int)guidCount);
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
