namespace TdbIO.Internal;

internal static class DrawingDimensionReader
{
    internal const int DimensionRowSize = 1496;
    internal const int DimensionSetRowSize = 144;
    internal const int ModelObjectLinkRowSize = 28;
    internal const int ReferenceRowSize = 48;
    internal const int CompactReferenceRowSize = 32;
    internal const int SetObjectReferenceRowSize = 40;

    private const uint DimensionType = 256;
    private const uint DimensionSetType = 257;
    private const int GuidLength = 16;

    public static DrawingDimension ReadDimension(ReadOnlySpan<byte> payload, long row)
    {
        if (Bytes.U32(payload, row + 1) != DimensionType)
            throw FormatError.At("unexpected drawing dimension type", row + 1);

        return new DrawingDimension(row, Bytes.U32(payload, row + 5), Bytes.U32(payload, row + 9),
            Bytes.U32(payload, row + 13), ReadPoint(payload, row + 25), ReadPoint(payload, row + 49),
            ReadPoint(payload, row + 169), Bytes.U32(payload, row + 1081), Bytes.U32(payload, row + 1085))
        {
            StoredSetReferencePoint = ReadPoint(payload, row + 121),
            PaperLineOffset = DrawingRecordReader.ReadFiniteCoordinate(payload, row + 193, "drawing dimension line offset"),
        };
    }

    public static DrawingDimensionSet ReadSet(ReadOnlySpan<byte> payload, long row)
    {
        if (Bytes.U32(payload, row + 1) != DimensionSetType)
            throw FormatError.At("unexpected drawing dimension set type", row + 1);

        return new DrawingDimensionSet(row, Bytes.U32(payload, row + 5), Bytes.U32(payload, row + 9));
    }

    public static DrawingDimensionModelObjectLink ReadModelObjectLink(ReadOnlySpan<byte> payload, long row) =>
        new(row, Bytes.U32(payload, row + 1), Bytes.U32(payload, row + 5),
            Bytes.U32(payload, row + 9), Bytes.Guid(payload, row + 13));

    public static DrawingDimensionObjectReference ReadObjectReference(ReadOnlyMemory<byte> payload,
        long row, int ordinal, int rowSize)
    {
        const int prefixSize = 3 * sizeof(uint) + GuidLength;
        return new DrawingDimensionObjectReference(row, ordinal, Bytes.U32(payload.Span, row + 1),
            Bytes.U32(payload.Span, row + 5), Bytes.U32(payload.Span, row + 9), Bytes.Guid(payload.Span, row + 13),
            payload.Slice((int)row + 1 + prefixSize, rowSize - prefixSize));
    }

    public static DrawingDimensionSetObjectReference ReadSetObjectReference(ReadOnlyMemory<byte> payload, long row)
    {
        const int prefixSize = 2 * sizeof(uint) + GuidLength;
        return new DrawingDimensionSetObjectReference(row, Bytes.U32(payload.Span, row + 1),
            Bytes.U32(payload.Span, row + 5), Bytes.Guid(payload.Span, row + 9),
            payload.Slice((int)row + 1 + prefixSize, SetObjectReferenceRowSize - prefixSize));
    }

    private static DrawingPoint3D ReadPoint(ReadOnlySpan<byte> payload, long offset) =>
        DrawingRecordReader.ReadFinitePoint(payload, offset, "drawing dimension coordinate");
}
