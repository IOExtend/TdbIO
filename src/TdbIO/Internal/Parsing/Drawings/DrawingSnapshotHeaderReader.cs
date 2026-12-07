using System.Text;

namespace TdbIO.Internal;

internal static class DrawingSnapshotHeaderReader
{
    internal const int ContentOffset = 144;
    private const int SizeOffset = 8;
    private const int TitleOffset = 24;
    private const byte ViewTag = 6;
    private const byte ObjectTag = 4;

    internal static bool HasHeader(ReadOnlySpan<byte> head) =>
        head.Length >= ContentOffset && head.StartsWith("DPM"u8) && head[7] == 0;

    internal static DrawingSnapshotDocument Read(byte[] payload, Encoding? textEncoding)
    {
        Bytes.Need(ContentOffset, 1 + sizeof(int), payload.Length, "first drawing snapshot view");
        if (payload[ContentOffset] != ViewTag)
            throw FormatError.At("unexpected first drawing snapshot view tag", ContentOffset);

        double width = ReadPositiveSize(payload, SizeOffset);
        double height = ReadPositiveSize(payload, SizeOffset + sizeof(double));
        string title = Bytes.Text(payload, TitleOffset, ContentOffset - TitleOffset, textEncoding);
        return new DrawingSnapshotDocument(payload, Bytes.U32(payload, 3), new DrawingSize(width, height), title,
            Bytes.I32(payload, ContentOffset + 1), textEncoding);
    }

    internal static DrawingSnapshotViewHeader ReadView(ReadOnlySpan<byte> payload, long offset, byte layout)
    {
        var (length, scaleOffset, countWidth) = layout switch
        {
            0x71 => (95, 85, sizeof(ushort)),
            0x74 or 0x76 => (113, 93, sizeof(uint)),
            0x78 => (121, 101, sizeof(uint)),
            _ => throw new NotSupportedException($"Drawing snapshot view header layout 0x{layout:X2} is not supported."),
        };
        Bytes.Need(offset, length, payload.Length, "drawing snapshot view header");
        if (payload[(int)offset] != ViewTag)
            throw FormatError.At("unexpected drawing snapshot view tag", offset);

        int id = Bytes.I32(payload, offset + 1);
        int originWidth = layout == 0x78 ? sizeof(double) : sizeof(float);
        var origin = new DrawingPoint2D(ReadPaperOrigin(payload, offset + 5, originWidth),
            ReadPaperOrigin(payload, offset + 5 + originWidth, originWidth));
        var frame = DrawingRecordReader.ReadCoordinateSystem(payload, offset + 5 + 2 * originWidth,
            "drawing snapshot view coordinate system value");
        double scale = DrawingRecordReader.ReadFiniteCoordinate(payload, offset + scaleOffset, "drawing snapshot view scale");
        if (scale <= 0)
            throw FormatError.At("drawing snapshot view scale must be positive", offset + scaleOffset);

        long next = offset + length;
        uint objects = countWidth == sizeof(ushort)
            ? Bytes.U16(payload, next - countWidth)
            : Bytes.U32(payload, next - countWidth);
        if (objects != 0)
        {
            Bytes.Need(next, 1, payload.Length, "first drawing snapshot graphic object tag");
            if (payload[(int)next] != ObjectTag)
                throw FormatError.At("unexpected first drawing snapshot graphic object tag", next);
        }

        return new DrawingSnapshotViewHeader(offset, id, origin, scale, objects, next)
        {
            CoordinateSystem = frame == default ? null : frame,
            StoredShorteningGap = layout == 0x78 ? DrawingRecordReader.ReadFiniteCoordinate(payload,
                offset + scaleOffset + sizeof(double), "drawing snapshot view shortening gap") : null,
        };
    }

    private static double ReadPositiveSize(ReadOnlySpan<byte> payload, int offset)
    {
        double dimension = Bytes.F64(payload, offset);
        if (!double.IsFinite(dimension) || dimension <= 0)
            throw FormatError.At("drawing snapshot dimensions must be positive and finite", offset);
        return dimension;
    }

    private static double ReadPaperOrigin(ReadOnlySpan<byte> payload, long offset, int width)
    {
        double value = width == sizeof(float) ? Bytes.F32(payload, offset) : Bytes.F64(payload, offset);
        if (!double.IsFinite(value)) throw FormatError.At("drawing snapshot view paper origin coordinate must be finite", offset);
        return value;
    }
}
