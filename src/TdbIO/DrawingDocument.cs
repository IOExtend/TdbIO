using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A drawing file (<c>.dg</c>) of version 9.52. Reads the header list and exposes the drawing sections as raw rows.</summary>
public sealed partial class DrawingDocument : TdbDocument
{
    private const int CountOffset = XsteelHeader.VersionEnd;
    private const int EntriesOffset = CountOffset + sizeof(uint);
    private const int EntryLength = sizeof(uint) + sizeof(byte);
    private const int SectionHeaderLength = 2 * sizeof(uint);

    private static ReadOnlySpan<byte> SectionPreamble => [0, 0, 0, 0x80, 0, 0, 0];

    private readonly byte[] _payload;
    private readonly Encoding? _textEncoding;

    private DrawingDocument(byte[] payload, string version, int entryCount, Encoding? textEncoding)
        : base(TdbFileKind.Drawing, [])
    {
        _payload = payload;
        _textEncoding = textEncoding;
        Version = version;
        HeaderEntryCount = entryCount;
    }

    /// <summary>The version text of the drawing header.</summary>
    public string Version { get; }

    /// <summary>The number of header list entries, including the last entry whose flag is zero.</summary>
    public int HeaderEntryCount { get; }

    /// <summary>The offset in the unpacked file of the first byte after the header list.</summary>
    public int ContentOffset => EntriesOffset + EntryLength * HeaderEntryCount;

    /// <summary>The bytes after the header list.</summary>
    public ReadOnlyMemory<byte> Content => _payload.AsMemory(ContentOffset);

    /// <summary>The whole unpacked file, header included.</summary>
    public ReadOnlyMemory<byte> Payload => _payload;

    /// <summary>Gets the raw identifier of a header list entry in file order.</summary>
    /// <param name="index">The zero-based index of the entry.</param>
    /// <returns>The stored identifier.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the list.</exception>
    public uint GetHeaderEntryId(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, HeaderEntryCount);
        return Bytes.U32(_payload, EntriesOffset + EntryLength * index);
    }

    /// <summary>Reads the sections after the drawing header in file order. Rows refer to the unpacked file buffer.</summary>
    /// <returns>Sections read and validated as the returned sequence is enumerated.</returns>
    /// <exception cref="InvalidDataException">The drawing content has a malformed section or preamble.</exception>
    public IEnumerable<DrawingSection> ReadSections()
    {
        int position = ContentOffset;
        int preambleLength = SectionPreamble.Length;
        Bytes.Need(position, preambleLength, _payload.Length, "drawing section preamble");
        if (!_payload.AsSpan(position, preambleLength).SequenceEqual(SectionPreamble))
            throw FormatError.At("unexpected drawing section preamble", position);
        position += preambleLength;

        do
        {
            Bytes.Need(position, SectionHeaderLength, _payload.Length, "drawing section header");
            uint count = Bytes.U32(_payload, position);
            uint rowSize = Bytes.U32(_payload, position + sizeof(uint));
            if (rowSize == 0) throw FormatError.At("drawing section row size is zero", position + sizeof(uint));

            int rowsOffset = position + SectionHeaderLength;
            ulong stride = 1UL + rowSize;
            ulong rowsLength = count * stride;
            if (rowsLength > (ulong)(_payload.Length - rowsOffset))
                throw FormatError.At("drawing section rows run past the end", position);

            int end = rowsOffset + (int)rowsLength;
            for (long marker = rowsOffset; marker < end; marker += (long)stride)
            {
                if (_payload[(int)marker] != 0x04)
                    throw FormatError.At("unexpected drawing section row flag", marker);
            }
            yield return new DrawingSection(position, count, rowSize, _payload.AsMemory(rowsOffset, (int)rowsLength));
            position = end;
        } while (position < _payload.Length);
    }

    internal static DrawingDocument Create(byte[] payload, Encoding? textEncoding)
    {
        ArgumentNullException.ThrowIfNull(payload);
        string version = XsteelHeader.ReadVersion(payload, "drawing container");
        if (version != "9.52") throw new NotSupportedException("drawing container version is not supported");

        long entryCount = (long)Bytes.U32(payload, CountOffset) + 1;
        Bytes.Need(EntriesOffset, EntryLength * entryCount, payload.Length, "drawing header list");
        for (int i = 0; i < entryCount; i++)
        {
            int flagOffset = EntriesOffset + EntryLength * i + sizeof(uint);
            byte expected = i == entryCount - 1 ? (byte)0 : (byte)4;
            if (payload[flagOffset] != expected)
                throw FormatError.At("unexpected drawing header list flag", flagOffset);
        }

        return new DrawingDocument(payload, version, (int)entryCount, textEncoding);
    }
}
