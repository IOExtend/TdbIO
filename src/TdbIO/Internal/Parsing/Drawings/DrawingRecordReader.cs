namespace TdbIO.Internal;

internal static class DrawingRecordReader
{
    internal const int ViewRowSize = 4740;

    public static DrawingView ReadView(ReadOnlySpan<byte> payload, long row)
    {
        if (Bytes.U32(payload, row + 1) != 260)
            throw FormatError.At("unexpected drawing view type", row + 1);
        return new DrawingView(row, Bytes.U32(payload, row + 5), Bytes.U32(payload, row + 9));
    }

    public static DrawingSize ReadSize(ReadOnlySpan<byte> payload, long firstRow, long copyRow)
    {
        long first = firstRow + 17;
        long copy = copyRow + 113;
        double width = Bytes.F64(payload, first);
        double height = Bytes.F64(payload, first + sizeof(double));
        if (!double.IsFinite(width) || width <= 0)
            throw FormatError.At("drawing width must be positive and finite", first);
        if (!double.IsFinite(height) || height <= 0)
            throw FormatError.At("drawing height must be positive and finite", first + sizeof(double));
        if (width != Bytes.F64(payload, copy))
            throw FormatError.At("drawing width differs from its second copy", copy);
        if (height != Bytes.F64(payload, copy + sizeof(double)))
            throw FormatError.At("drawing height differs from its second copy", copy + sizeof(double));
        return new DrawingSize(width, height);
    }

    public static long CheckSizeRowTag(ReadOnlySpan<byte> payload, long row, uint rowTag)
    {
        if (Bytes.U32(payload, row + 1) != rowTag)
            throw FormatError.At("unexpected drawing size row tag", row + 1);
        return row;
    }
}
