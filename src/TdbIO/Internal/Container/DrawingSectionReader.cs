namespace TdbIO.Internal;

/// <summary>Reads the shared section framing of drawing and drawing layout files.</summary>
internal sealed class DrawingSectionReader(byte[] payload, int contentOffset, bool hasPreamble = false)
{
    public const int HeaderLength = 2 * sizeof(uint);
    private static ReadOnlySpan<byte> Preamble => [0, 0, 0, 0x80, 0, 0, 0];
    private readonly List<DrawingSection> _sections = [];
    private int _nextOffset = contentOffset;

    public IEnumerable<DrawingSection> Read()
    {
        for (int ordinal = 0; TryRead(ordinal, out DrawingSection section); ordinal++)
            yield return section;
    }

    private bool TryRead(int ordinal, out DrawingSection section)
    {
        lock (_sections)
        {
            if (ordinal < _sections.Count)
            {
                section = _sections[ordinal];
                return true;
            }
            if (_sections.Count != 0 && _nextOffset == payload.Length)
            {
                section = default;
                return false;
            }

            int position = _sections.Count == 0 && hasPreamble ? ReadPreamble(_nextOffset) : _nextOffset;
            section = ReadSection(position);
            _sections.Add(section);
            _nextOffset = position + HeaderLength + section.Rows.Length;
            return true;
        }
    }

    private int ReadPreamble(int position)
    {
        Bytes.Need(position, Preamble.Length, payload.Length, "drawing section preamble");
        if (!payload.AsSpan(position, Preamble.Length).SequenceEqual(Preamble))
            throw FormatError.At("unexpected drawing section preamble", position);
        return position + Preamble.Length;
    }

    private DrawingSection ReadSection(int position)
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
        return new DrawingSection(position, count, rowSize, payload.AsMemory(rowsOffset, (int)rowsLength));
    }
}
