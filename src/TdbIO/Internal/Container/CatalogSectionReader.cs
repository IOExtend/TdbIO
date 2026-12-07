namespace TdbIO.Internal;

/// <summary>Reads a catalog section with count, body width, and one marker byte per row.</summary>
internal static class CatalogSectionReader
{
    internal static (int Count, ReadOnlyMemory<byte> Rows) Read(byte[] data, int offset, int width, string catalog)
    {
        int rowCount = Bytes.I32(data, offset);
        int storedWidth = Bytes.I32(data, offset + 4);
        if (rowCount < 0)
            throw FormatError.At($"negative {catalog} row count", offset);
        if (storedWidth != width)
            throw FormatError.At($"unexpected {catalog} row size", offset + 4);

        int stride = width + 1;
        long length = (long)rowCount * stride;
        int start = offset + 8;
        Bytes.Need(start, length, data.Length, $"{catalog} section");
        int end = start + (int)length;
        for (int row = start; row < end; row += stride)
            if (data[row] != 0x04)
                throw FormatError.At($"unexpected {catalog} row marker", row);

        return (rowCount, data.AsMemory(start, (int)length));
    }
}
