namespace TdbIO.Internal;

/// <summary>Recognises the uncompressed drawing layout header and locates its first section.</summary>
internal static class DrawingLayoutHeader
{
    public const int EntriesOffset = XsteelHeader.VersionEnd + sizeof(uint);
    public const int EntryLength = sizeof(uint) + sizeof(byte);

    public static bool TryRead(ReadOnlySpan<byte> data, out int sectionsOffset, out uint sizeRowWidth)
    {
        sectionsOffset = 0;
        sizeRowWidth = 0;
        if (data.StartsWith("Xsteel\x20 7.98"u8))
            sizeRowWidth = 144;
        else if (data.StartsWith("Xsteel\x20 9.52"u8))
            sizeRowWidth = 168;
        else
            return false;

        if (data.Length < EntriesOffset) return false;
        uint count = Bytes.U32(data, XsteelHeader.VersionEnd);
        long end = EntriesOffset + EntryLength * (long)count + sizeof(uint);
        if (end > data.Length - DrawingSectionReader.HeaderLength) return false;
        if (Bytes.U32(data, end + sizeof(uint)) != sizeRowWidth) return false;

        int lastId = (int)end - sizeof(uint);
        for (int flag = EntriesOffset + sizeof(uint); flag < lastId; flag += EntryLength)
        {
            if (data[flag] != 0x04) return false;
        }
        sectionsOffset = (int)end;
        return true;
    }
}
