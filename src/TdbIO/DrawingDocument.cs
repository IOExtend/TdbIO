using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A drawing file (<c>.dg</c>) of version 9.52. Reads the header list and exposes the drawing sections as raw rows.</summary>
public sealed partial class DrawingDocument : TdbDocument
{
    private const int CountOffset = XsteelHeader.VersionEnd;
    private const int EntriesOffset = CountOffset + sizeof(uint);
    private const int EntryLength = sizeof(uint) + sizeof(byte);
    private const int SectionHeaderLength = DrawingSectionReader.HeaderLength;
    private const int TextSectionOrdinal = 17;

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
        foreach (DrawingSection section in DrawingSectionReader.Read(_payload, SectionsOffset()))
            yield return section;
    }

    /// <summary>Reads the drawing's stored text chains, including the bytes of embedded XML.</summary>
    /// <returns>Chains in the file order of their head rows.</returns>
    /// <exception cref="InvalidDataException">A section through the text section or one of its chains is malformed.</exception>
    public TextSection ReadTextSection()
    {
        DrawingSection section = ReadSection(TextSectionOrdinal, TextSectionReader.DrawingRowLength - 1, "text");
        return TextSectionReader.ReadDrawingSection(_payload, section);
    }

    private DrawingSection ReadSection(int ordinal, uint rowSize, string name)
    {
        DrawingSection section = ReadSections().Skip(ordinal).FirstOrDefault();
        if (section.RowSize == 0) throw FormatError.At($"drawing {name} section is missing", _payload.Length);
        if (section.RowSize != rowSize)
            throw FormatError.At($"unexpected drawing {name} section row size", section.Offset + sizeof(uint));
        return section;
    }

    private DrawingViewCoordinateSystem ReadCoordinateSystem(long offset, string coordinateName)
    {
        const int pointLength = 3 * sizeof(double);
        return new DrawingViewCoordinateSystem(ReadFinitePoint(offset, coordinateName),
            ReadFinitePoint(offset + pointLength, coordinateName), ReadFinitePoint(offset + 2 * pointLength, coordinateName));
    }

    private DrawingPoint3D ReadFinitePoint(long offset, string name) =>
        new(ReadFiniteCoordinate(offset, name), ReadFiniteCoordinate(offset + sizeof(double), name),
            ReadFiniteCoordinate(offset + 2 * sizeof(double), name));

    private double ReadFiniteCoordinate(long offset, string name)
    {
        double coordinate = Bytes.F64(_payload, offset);
        if (!double.IsFinite(coordinate)) throw FormatError.At($"{name} must be finite", offset);
        return coordinate;
    }

    private int SectionsOffset()
    {
        int position = ContentOffset;
        int preambleLength = SectionPreamble.Length;
        Bytes.Need(position, preambleLength, _payload.Length, "drawing section preamble");
        if (!_payload.AsSpan(position, preambleLength).SequenceEqual(SectionPreamble))
            throw FormatError.At("unexpected drawing section preamble", position);
        return position + preambleLength;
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
