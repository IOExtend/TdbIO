using System.Text;

namespace TdbIO.Internal;

internal readonly record struct Nc1SourceLine(string Text, long Offset, int Number);

/// <summary>Reads physical ASCII lines in a DSTV NC file, preserving byte and line offsets.</summary>
internal ref struct Nc1LineReader
{
    private const int MaxLineLength = 4096;

    private readonly ReadOnlySpan<byte> _data;
    private int _position;
    private int _lineNumber;

    public Nc1LineReader(ReadOnlySpan<byte> data)
    {
        _data = data;
        _position = 0;
        _lineNumber = 0;
    }

    public int LineNumber => _lineNumber;

    public bool TryReadLine(out Nc1SourceLine line)
    {
        if (_position >= _data.Length)
        {
            line = default;
            return false;
        }

        int start = _position;
        int number = ++_lineNumber;

        for (int i = start; i < _data.Length; i++)
        {
            byte b = _data[i];
            if (b == '\r')
            {
                if (i + 1 >= _data.Length || _data[i + 1] != '\n')
                    throw FormatError.At("CR not followed by LF", i, number);
                line = new Nc1SourceLine(Encoding.ASCII.GetString(_data[start..i]), start, number);
                _position = i + 2;
                return true;
            }
            if (b == '\n') throw FormatError.At("LF without CR", i, number);
            if (b >= 0x80) throw FormatError.At($"byte 0x{b:X2} is not ASCII", i, number);
            if (b < 0x20 || b == 0x7F) throw FormatError.At($"control byte 0x{b:X2}", i, number);
            if (i - start >= MaxLineLength)
                throw FormatError.At("line is longer than the 4096 character limit", start, number);
        }

        throw FormatError.At("DSTV file is cut: the last line does not end with CR LF", start, number);
    }

    public Nc1SourceLine ReadLine(string eofMessage, long eofOffset)
    {
        if (!TryReadLine(out Nc1SourceLine line))
            throw FormatError.At(eofMessage, eofOffset, _lineNumber + 1);
        return line;
    }

    internal static bool HasHeader(ReadOnlySpan<byte> head)
    {
        while (head.StartsWith("**"u8))
        {
            int end = head.IndexOf("\r\n"u8);
            if (end < 0) return false;
            head = head[(end + 2)..];
        }
        return head.StartsWith("ST\r\n"u8);
    }

    internal static bool IsComment(string text) => text.StartsWith("**", StringComparison.Ordinal);

    internal static IEnumerable<Nc1SourceLine> ReadBodyLines(IReadOnlyList<string> raw, int headLine, long headOffset)
    {
        long offset = headOffset + 4; // Two-character block code and CR LF.
        for (int i = 0; i < raw.Count; i++)
        {
            string row = raw[i];
            if (!IsComment(row))
                yield return new Nc1SourceLine(row, offset, headLine + i + 1);
            offset += row.Length + 2;
        }
    }
}
