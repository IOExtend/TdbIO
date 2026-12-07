using System.Text;

namespace TdbIO.Internal;

internal static class DrawingDatabaseReader
{
    private const int HeaderLength = 76;
    private const int HeaderMarkerOffset = 16;
    private const uint HeaderMarker = 0xDBCEC0BC;
    private const uint SectionMarker = 0xDBCEC066;
    private const int SectionHeaderLength = 3 * sizeof(uint);
    private const int GuidLength = 16;
    private const int RowReferenceLength = sizeof(uint) + GuidLength;
    internal const int RowOverhead = 1 + 2 * RowReferenceLength;

    public static DrawingDatabaseDocument Read(byte[] payload, Encoding? textEncoding)
    {
        string version = XsteelHeader.ReadVersion(payload, "drawing database");
        if (version != "9.52") throw new NotSupportedException("drawing database version is not supported");
        Bytes.Need(0, HeaderLength, payload.Length, "drawing database header");
        if (Bytes.U32(payload, HeaderMarkerOffset) != HeaderMarker)
            throw FormatError.At("unexpected drawing database header marker", HeaderMarkerOffset);

        int offset = HeaderLength;
        var sections = new List<DrawingDatabaseSection>();
        do
        {
            int start = offset;
            Bytes.Need(offset, SectionHeaderLength, payload.Length, "drawing database section header");
            if (Bytes.U32(payload, offset) != SectionMarker)
                throw FormatError.At("unexpected drawing database section marker", offset);
            uint rowSize = Bytes.U32(payload, offset + sizeof(uint));
            uint descriptorCount = Bytes.U32(payload, offset + 2 * sizeof(uint));
            if (rowSize == 0 || rowSize > int.MaxValue - RowOverhead)
                throw FormatError.At("invalid drawing database row size", offset + sizeof(uint));
            if (descriptorCount > rowSize)
                throw FormatError.At("drawing database descriptor count exceeds row size", offset + 2 * sizeof(uint));

            offset += SectionHeaderLength;
            Bytes.Need(offset, (long)descriptorCount * sizeof(uint), payload.Length, "drawing database descriptors");
            var descriptors = new uint[descriptorCount];
            for (int i = 0; i < descriptors.Length; i++, offset += sizeof(uint))
            {
                uint descriptor = Bytes.U32(payload, offset);
                if (descriptor > 1) throw FormatError.At("unexpected drawing database descriptor", offset);
                descriptors[i] = descriptor;
            }

            int rowsOffset = offset;
            int stride = (int)rowSize + RowOverhead;
            Bytes.Need(offset, 1, payload.Length, "drawing database row or terminator");
            while (payload[offset] != 0)
            {
                if (payload[offset] != 4) throw FormatError.At("unexpected drawing database row flag", offset);
                Bytes.Need(offset, stride, payload.Length, "drawing database row");
                offset += stride;
                Bytes.Need(offset, 1, payload.Length, "drawing database row or terminator");
            }

            var rows = payload.AsMemory(rowsOffset, offset - rowsOffset);
            sections.Add(new DrawingDatabaseSection(sections.Count, start, offset + 1, (int)rowSize,
                Array.AsReadOnly(descriptors), rows, rowsOffset));
            offset++;
        } while (offset < payload.Length);

        return new DrawingDatabaseDocument(version, payload, HeaderLength, sections.AsReadOnly(), textEncoding);
    }

    internal static DrawingDatabaseRow ReadRow(ReadOnlyMemory<byte> rows, int offset, int rowSize, int fileOffset)
    {
        int trailer = offset + 1 + rowSize;
        return new DrawingDatabaseRow(fileOffset, rows.Span[offset], rows.Slice(offset + 1, rowSize),
            Bytes.U32(rows.Span, trailer), new Guid(rows.Span.Slice(trailer + sizeof(uint), GuidLength)),
            Bytes.U32(rows.Span, trailer + RowReferenceLength),
            new Guid(rows.Span.Slice(trailer + RowReferenceLength + sizeof(uint), GuidLength)));
    }
}
