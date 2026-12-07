using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>An uncompressed Tekla drawing layout (<c>.lay</c>) of version 7.98 or 9.52.</summary>
public sealed class DrawingLayoutDocument : TdbDocument
{
    private const int NameOffset = 13;
    private const int NameLength = 64;
    private const int TableSetIdOffset = 81;
    private const uint TableSetRowSize = 176;
    private const int TableOwnerIdOffset = 269;
    private const int ReferencedTableIdOffset = TableOwnerIdOffset + sizeof(uint);
    private const int TableScaleOffset = 281;
    private const int TableXOffset = 289;
    private const int TableYOffset = 297;
    private const int TableCornerOffset = 305;
    private const int ReferenceCornerOffset = 309;
    private const int TableFlagsOffset = 569;
    private const uint OptionRowSize = 160;
    private const uint FrameRowSize = 80;

    private readonly byte[] _payload;
    private readonly Encoding _textEncoding;
    private readonly uint _sizeRowWidth;
    private readonly DrawingSectionReader _sections;

    private DrawingLayoutDocument(byte[] payload, string version, int contentOffset, uint sizeRowWidth, Encoding? textEncoding)
        : base(TdbFileKind.DrawingLayout, [])
    {
        _payload = payload;
        _textEncoding = textEncoding ?? TextDecoding.StrictAscii;
        _sizeRowWidth = sizeRowWidth;
        Version = version;
        ContentOffset = contentOffset;
        _sections = new DrawingSectionReader(payload, contentOffset);
    }

    /// <summary>The version text of the header.</summary>
    public string Version { get; }

    /// <summary>The number of header identifiers, including the last unflagged identifier.</summary>
    public int HeaderEntryCount =>
        (ContentOffset - DrawingLayoutHeader.EntriesOffset - sizeof(uint)) / DrawingLayoutHeader.EntryLength + 1;

    /// <summary>The offset of the first section in the file.</summary>
    public int ContentOffset { get; }

    /// <summary>The bytes after the header list.</summary>
    public ReadOnlyMemory<byte> Content => _payload.AsMemory(ContentOffset);

    /// <summary>The whole file, header included.</summary>
    public ReadOnlyMemory<byte> Payload => _payload;

    /// <summary>Gets the raw identifier of a header list entry in file order.</summary>
    /// <param name="index">The zero-based index of the entry.</param>
    /// <returns>The stored identifier.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the list.</exception>
    public uint GetHeaderEntryId(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, HeaderEntryCount);
        return Bytes.U32(_payload, DrawingLayoutHeader.EntriesOffset + DrawingLayoutHeader.EntryLength * index);
    }

    /// <summary>Reads the raw layout sections in file order.</summary>
    /// <returns>Sections read and validated as the returned sequence is enumerated.</returns>
    /// <exception cref="InvalidDataException">A section header, row count or row flag is invalid.</exception>
    public IEnumerable<DrawingSection> ReadSections() => _sections.Read();

    /// <summary>Reads the named size records in file order.</summary>
    /// <returns>The sizes and their stored primary table set identifiers.</returns>
    /// <exception cref="InvalidDataException">The size section or a size record is malformed.</exception>
    public IEnumerable<DrawingLayoutSize> ReadSizes()
    {
        DrawingSection section = ReadSections().First();
        int dimensionOffset = Version == "7.98" ? 113 : 97;
        long start = section.Offset + DrawingSectionReader.HeaderLength;
        int stride = (int)_sizeRowWidth + 1;
        for (int offset = 0; offset < section.Rows.Length; offset += stride)
        {
            long row = start + offset;
            uint type = Bytes.U32(_payload, row + 1);
            if (type is not (260 or 261))
                throw FormatError.At("unexpected drawing layout size type", row + 1);

            long widthOffset = row + dimensionOffset;
            double width = Bytes.F64(_payload, widthOffset);
            double height = Bytes.F64(_payload, widthOffset + sizeof(double));
            DrawingSize? size = null;
            if (width != 0 || height != 0)
            {
                if (!double.IsFinite(width) || width <= 0)
                    throw FormatError.At("layout width must be positive and finite", widthOffset);
                if (!double.IsFinite(height) || height <= 0)
                    throw FormatError.At("layout height must be positive and finite", widthOffset + sizeof(double));
                size = new DrawingSize(width, height);
            }
            yield return new DrawingLayoutSize(row, Bytes.U32(_payload, row + 5), type, ReadName(row), size,
                Bytes.U32(_payload, row + TableSetIdOffset));
        }
    }

    /// <summary>Reads the named table sets in file order.</summary>
    /// <returns>The table set identifiers, type codes and names.</returns>
    /// <exception cref="InvalidDataException">The table set section or one of its records is malformed.</exception>
    public IEnumerable<DrawingLayoutTableSet> ReadTableSets()
    {
        DrawingSection section = ReadSection(1, TableSetRowSize, "table set");

        long start = section.Offset + DrawingSectionReader.HeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += (int)TableSetRowSize + 1)
        {
            long row = start + offset;
            uint type = Bytes.U32(_payload, row + 1);
            if (type is not (0 or 262))
                throw FormatError.At("unexpected drawing layout table set type", row + 1);
            yield return new DrawingLayoutTableSet(row, Bytes.U32(_payload, row + 5), type, ReadName(row));
        }
    }

    /// <summary>Reads the layout tables in file order.</summary>
    /// <returns>The named table records with their stored links, placement and flags.</returns>
    /// <exception cref="InvalidDataException">The table section or one of its records is malformed.</exception>
    public IEnumerable<DrawingLayoutTable> ReadTables()
    {
        uint rowSize = Version == "7.98" ? 572u : 580u;
        DrawingSection section = ReadSection(2, rowSize, "table");
        long start = section.Offset + DrawingSectionReader.HeaderLength;
        int stride = (int)rowSize + 1;
        for (int offset = 0; offset < section.Rows.Length; offset += stride)
        {
            long row = start + offset;
            uint type = Bytes.U32(_payload, row + 1);
            if (type is not (262 or 263))
                throw FormatError.At("unexpected drawing layout table type", row + 1);

            uint reference = Bytes.U32(_payload, row + ReferencedTableIdOffset);
            yield return new DrawingLayoutTable(row, Bytes.U32(_payload, row + 5), type,
                ReadName(row, TableOwnerIdOffset - NameOffset), Bytes.U32(_payload, row + TableOwnerIdOffset),
                reference == 0 ? null : reference)
            {
                Scale = Bytes.F64(_payload, row + TableScaleOffset),
                XOffset = Bytes.F64(_payload, row + TableXOffset),
                YOffset = Bytes.F64(_payload, row + TableYOffset),
                TableCornerCode = Bytes.U32(_payload, row + TableCornerOffset),
                ReferenceCornerCode = Bytes.U32(_payload, row + ReferenceCornerOffset),
                Flags = Bytes.U32(_payload, row + TableFlagsOffset),
            };
        }
    }

    /// <summary>Reads the stored layout options in file order.</summary>
    /// <returns>Option records in version 9.52, or an empty sequence for version 7.98.</returns>
    /// <exception cref="InvalidDataException">The option section or one of its records is malformed.</exception>
    public IEnumerable<DrawingLayoutOption> ReadOptions()
    {
        if (Version == "7.98") yield break;

        DrawingSection section = ReadSection(3, OptionRowSize, "option");
        long start = section.Offset + DrawingSectionReader.HeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += (int)OptionRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != 328)
                throw FormatError.At("unexpected drawing layout option type", row + 1);

            yield return new DrawingLayoutOption(row, Bytes.U32(_payload, row + 5),
                Bytes.U32(_payload, row + 9), Bytes.U32(_payload, row + 13),
                Bytes.Text(_payload, row + 17, 128, _textEncoding), Bytes.I32(_payload, row + 145),
                Bytes.F64(_payload, row + 153));
        }
    }

    /// <summary>Reads the stored frame records in file order.</summary>
    /// <returns>Frame records in version 9.52, or an empty sequence for version 7.98.</returns>
    /// <exception cref="InvalidDataException">The frame section or one of its records is malformed.</exception>
    public IEnumerable<DrawingLayoutFrame> ReadFrames()
    {
        if (Version == "7.98") yield break;

        DrawingSection section = ReadSection(4, FrameRowSize, "frame");
        long start = section.Offset + DrawingSectionReader.HeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += (int)FrameRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != 329)
                throw FormatError.At("unexpected drawing layout frame type", row + 1);

            yield return new DrawingLayoutFrame(row, Bytes.U32(_payload, row + 5),
                Bytes.U32(_payload, row + 9), Bytes.U32(_payload, row + 13),
                Bytes.U32(_payload, row + 17), Bytes.U32(_payload, row + 21),
                Bytes.F64(_payload, row + 25), Bytes.F64(_payload, row + 33),
                Bytes.F64(_payload, row + 41), Bytes.F64(_payload, row + 49));
        }
    }

    private DrawingSection ReadSection(int ordinal, uint rowSize, string name)
    {
        DrawingSection section = ReadSections().Skip(ordinal).FirstOrDefault();
        if (section.RowSize == 0)
            throw FormatError.At($"drawing layout {name} section is missing", _payload.Length);
        if (section.RowSize != rowSize)
            throw FormatError.At($"unexpected drawing layout {name} row size", section.Offset + sizeof(uint));
        return section;
    }

    private string ReadName(long row, int length = NameLength)
    {
        string name = Bytes.Text(_payload, row + NameOffset, length, _textEncoding);
        if (name.Length == 0) throw FormatError.At("drawing layout name is empty", row + NameOffset);
        return name;
    }

    internal static DrawingLayoutDocument Create(byte[] payload, Encoding? textEncoding)
    {
        if (!DrawingLayoutHeader.TryRead(payload, out int sectionsOffset, out uint sizeRowWidth))
            throw FormatError.At("invalid drawing layout header", 0);
        string version = XsteelHeader.ReadVersion(payload, "drawing layout");
        return new DrawingLayoutDocument(payload, version, sectionsOffset, sizeRowWidth, textEncoding);
    }
}
