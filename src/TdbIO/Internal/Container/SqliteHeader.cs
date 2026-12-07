namespace TdbIO.Internal;

/// <summary>Reads the header fields that describe the size of a SQLite 3 database.</summary>
internal static class SqliteHeader
{
    public const int Length = 100;
    public static ReadOnlySpan<byte> Signature => "SQLite format 3\0"u8;

    public static (ushort PageSize, uint PageCount) Read(ReadOnlySpan<byte> head, long length, List<string> warnings)
    {
        if (!head.StartsWith(Signature)) throw FormatError.At("not an SQLite 3 database", 0);
        Bytes.Need(0, 32, head.Length, "SQLite header");
        ushort pageSize = Bytes.U16BE(head, 16);
        uint pageCount = Bytes.U32BE(head, 28);
        if ((long)pageSize * pageCount != length)
            warnings.Add($"file length {length} is not page size {pageSize} times page count {pageCount} (offsets 0x10 and 0x1C)");
        return (pageSize, pageCount);
    }
}
