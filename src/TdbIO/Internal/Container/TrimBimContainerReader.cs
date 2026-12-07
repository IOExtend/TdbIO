using System.Text;

namespace TdbIO.Internal;

internal static class TrimBimContainerReader
{
    private const int HeaderSize = 8;
    private const int GuidSize = 16;
    private static readonly Encoding TrimBimStringEncoding = new UTF8Encoding(false, true);

    internal static bool HasHeader(ReadOnlySpan<byte> head) =>
        head.Length >= HeaderSize && head.Slice(4, 4).SequenceEqual("TRB8"u8) &&
        Bytes.U32(head, 0) is >= HeaderSize and <= int.MaxValue;

    internal static TrimBimDocument Read(byte[] payload)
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

    internal static long? ReadTableField(ReadOnlySpan<byte> bytes, long table, int index, int width = sizeof(uint))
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

    internal static long FollowOffset(ReadOnlySpan<byte> bytes, long field)
    {
        uint displacement = Bytes.U32(bytes, field);
        if (displacement < (field == 0 ? HeaderSize : sizeof(uint)))
            throw FormatError.At("Invalid TrimBIM offset", field);
        return field + displacement;
    }

    internal static uint ReadVectorCount(ReadOnlySpan<byte> bytes, long vector, int width)
    {
        uint count = Bytes.U32(bytes, vector);
        Bytes.Need(vector + sizeof(uint), (long)count * width, bytes.Length, "TrimBIM vector");
        return count;
    }

    internal static string ReadTrimBimString(ReadOnlySpan<byte> bytes, long target)
    {
        long start = target + sizeof(uint);
        int length = (int)ReadVectorCount(bytes, target, sizeof(byte));
        long end = start + length;
        Bytes.Need(end, 1, bytes.Length, "TrimBIM string terminator");
        if (bytes[(int)end] != 0) throw FormatError.At("Missing TrimBIM string terminator", end);
        return Bytes.LengthDelimitedText(bytes, start, length, TrimBimStringEncoding);
    }

    internal static string? ReadTrimBimStringField(ReadOnlySpan<byte> bytes, long table, int index)
        => ReadTableField(bytes, table, index) is long field
            ? ReadTrimBimString(bytes, FollowOffset(bytes, field)) : null;
}
