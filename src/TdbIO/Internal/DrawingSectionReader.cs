namespace TdbIO.Internal;

/// <summary>Reads the shared section framing of drawing and drawing layout files.</summary>
internal static class DrawingSectionReader
{
    public const int HeaderLength = 2 * sizeof(uint);

    public static IEnumerable<DrawingSection> Read(byte[] payload, int position)
    {
        do
        {
            Bytes.Need(position, HeaderLength, payload.Length, "drawing section header");
            uint count = Bytes.U32(payload, position);
            uint rowSize = Bytes.U32(payload, position + sizeof(uint));
            if (rowSize == 0) throw FormatError.At("drawing section row size is zero", position + sizeof(uint));

            int rowsOffset = position + HeaderLength;
            ulong stride = 1UL + rowSize;
            ulong rowsLength = count * stride;
            if (rowsLength > (ulong)(payload.Length - rowsOffset))
                throw FormatError.At("drawing section rows run past the end", position);

            int end = rowsOffset + (int)rowsLength;
            for (long marker = rowsOffset; marker < end; marker += (long)stride)
            {
                if (payload[(int)marker] != 0x04)
                    throw FormatError.At("unexpected drawing section row flag", marker);
            }
            yield return new DrawingSection(position, count, rowSize, payload.AsMemory(rowsOffset, (int)rowsLength));
            position = end;
        } while (position < payload.Length);
    }

}
