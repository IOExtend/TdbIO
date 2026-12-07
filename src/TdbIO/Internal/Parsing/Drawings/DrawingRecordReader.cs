namespace TdbIO.Internal;

internal static class DrawingRecordReader
{
    internal const int ViewRowSize = 4740;
    internal const int ViewPlacementLinkRowSize = 60;
    internal const int ViewShorteningRowSize = 32;
    internal const int ModelObjectReferenceRowSize = 664;
    internal const int MarkRowSize = 584;
    internal const int ObjectIndexRowSize = 24;
    internal const int GridRowSize = 240;
    internal const int GridLineRowSize = 296;
    internal const int SectionMarkRowSize = 964;

    private const int ViewModelObjectGuidOffset = 25;
    private const int FirstViewCoordinateSystemOffset = 49;
    private const int FirstViewPlanarBoundsOffset = 121;
    private const int SecondViewCoordinateSystemOffset = 169;
    private const int SecondViewPlanarBoundsOffset = 241;
    private const int FirstViewPositionOffset = 353;
    private const int ViewScaleOffset = 385;
    private const int ViewShorteningGapOffset = 409;
    private const int SecondViewPositionOffset = 1337;
    private static readonly int[] ViewLabelTextOffsets = [2793, 2797, 2801, 2805];
    private static readonly int[] MarkTextOffsets = [409, 413, 417, 429, 433];

    public static DrawingView ReadView(ReadOnlySpan<byte> payload, long row)
    {
        if (Bytes.U32(payload, row + 1) != 260)
            throw FormatError.At("unexpected drawing view type", row + 1);
        return new DrawingView(row, Bytes.U32(payload, row + 5), Bytes.U32(payload, row + 9));
    }

    public static DrawingModelObjectReference ReadModelObjectReference(ReadOnlySpan<byte> payload, long row)
    {
        if (Bytes.U32(payload, row + 1) != 259)
            throw FormatError.At("unexpected drawing model object reference type", row + 1);
        return new DrawingModelObjectReference(row, Bytes.U32(payload, row + 5), Bytes.U32(payload, row + 9),
            Bytes.Guid(payload, row + 17));
    }

    public static DrawingObjectIndexEntry ReadObjectIndexEntry(ReadOnlySpan<byte> payload, long row) =>
        new(row, Bytes.U32(payload, row + 1), Bytes.U32(payload, row + 5),
            Bytes.U32(payload, row + 9), Bytes.U32(payload, row + 13));

    public static DrawingGrid ReadGrid(ReadOnlySpan<byte> payload, long row)
    {
        if (Bytes.U32(payload, row + 1) != 275)
            throw FormatError.At("unexpected drawing grid type", row + 1);

        return new DrawingGrid(row, Bytes.U32(payload, row + 5), Bytes.U32(payload, row + 9),
            Bytes.Guid(payload, row + 157), Bytes.U32(payload, row + 173));
    }

    public static DrawingGridLine ReadGridLine(ReadOnlySpan<byte> payload, long row)
    {
        if (Bytes.U32(payload, row + 1) != 302)
            throw FormatError.At("unexpected drawing grid line type", row + 1);

        return new DrawingGridLine(row, Bytes.U32(payload, row + 5), Bytes.U32(payload, row + 9),
            Bytes.U32(payload, row + 13), Bytes.Guid(payload, row + 177),
            Bytes.U32(payload, row + 93), Bytes.U32(payload, row + 113))
        {
            LineTypeCode = Bytes.U32(payload, row + 65),
            ColorCode = Bytes.U32(payload, row + 69),
            Field209 = ReadGridLinePoint(payload, row + 209, row + 241),
            Field225 = ReadGridLinePoint(payload, row + 225, row + 249),
        };
    }

    public static DrawingSectionMark ReadSectionMark(ReadOnlySpan<byte> payload, long row)
    {
        if (Bytes.U32(payload, row + 1) != 273)
            throw FormatError.At("unexpected drawing section mark type", row + 1);

        const string coordinate = "drawing section mark coordinate";
        uint sectionView = Bytes.U32(payload, row + 249);
        return new DrawingSectionMark(row, Bytes.U32(payload, row + 5), Bytes.U32(payload, row + 9),
            Bytes.U32(payload, row + 13), ReadFinitePoint(payload, row + 17, coordinate),
            ReadFinitePoint(payload, row + 41, coordinate), Bytes.U32(payload, row + 401),
            Bytes.U32(payload, row + 405), Bytes.U32(payload, row + 609), Bytes.U32(payload, row + 613))
        {
            SectionViewNumber = sectionView == 0 ? null : sectionView,
        };
    }

    private static DrawingPoint3D ReadGridLinePoint(ReadOnlySpan<byte> payload, long xyOffset, long zOffset)
    {
        const string name = "drawing grid line coordinate";
        return new DrawingPoint3D(ReadFiniteCoordinate(payload, xyOffset, name),
            ReadFiniteCoordinate(payload, xyOffset + sizeof(double), name), ReadFiniteCoordinate(payload, zOffset, name));
    }

    public static DrawingViewPlacementLink ReadViewPlacementLink(ReadOnlyMemory<byte> payload, long row)
    {
        const int prefixSize = 5 * sizeof(uint);
        var fields = payload.Span;
        return new DrawingViewPlacementLink(row, Bytes.U32(fields, row + 1), Bytes.U32(fields, row + 5),
            Bytes.U32(fields, row + 9), (DrawingViewPlacementDirection)Bytes.U32(fields, row + 13),
            Bytes.U32(fields, row + 17), payload.Slice((int)row + 1 + prefixSize, ViewPlacementLinkRowSize - prefixSize));
    }

    public static DrawingViewShorteningInterval ReadViewShorteningInterval(ReadOnlySpan<byte> payload, long row)
    {
        double startX = ReadFiniteCoordinate(payload, row + 17, "drawing view shortening start");
        double endX = ReadFiniteCoordinate(payload, row + 25, "drawing view shortening end");
        if (endX < startX)
            throw FormatError.At("drawing view shortening end precedes start", row + 25);

        return new DrawingViewShorteningInterval(row, Bytes.U32(payload, row + 1), Bytes.U32(payload, row + 5),
            Bytes.U32(payload, row + 9), Bytes.U32(payload, row + 13), startX, endX);
    }

    public static IEnumerable<DrawingViewLabelLink> ReadViewLabelLinks(ReadOnlyMemory<byte> payload,
        IEnumerable<DrawingView> views)
    {
        foreach (DrawingView view in views)
        {
            foreach (int field in ViewLabelTextOffsets)
            {
                uint head = Bytes.U32(payload.Span, view.Offset + field);
                if (head != 0)
                    yield return new DrawingViewLabelLink(view, field, head);
            }
        }
    }

    public static IEnumerable<DrawingMarkTextLink> ReadMarkTextLinks(ReadOnlyMemory<byte> payload, IEnumerable<long> rows)
    {
        foreach (long row in rows)
        {
            if (Bytes.U32(payload.Span, row + 1) != 264)
                throw FormatError.At("unexpected drawing mark type", row + 1);

            uint id = Bytes.U32(payload.Span, row + 5);
            uint view = Bytes.U32(payload.Span, row + 9);
            foreach (int field in MarkTextOffsets)
                yield return new DrawingMarkTextLink(row, field, id, view, Bytes.U32(payload.Span, row + field));
        }
    }

    public static DrawingViewGeometry ReadViewGeometry(ReadOnlySpan<byte> payload, DrawingView view)
    {
        long row = view.Offset;
        long scaleOffset = row + ViewScaleOffset;
        double scale = Bytes.F64(payload, scaleOffset);
        if (!double.IsFinite(scale) || scale <= 0)
            throw FormatError.At("drawing view scale must be positive and finite", scaleOffset);

        Guid modelObjectGuid = Bytes.Guid(payload, row + ViewModelObjectGuidOffset);
        return new DrawingViewGeometry(view, ReadViewCoordinateSystem(payload, row + FirstViewCoordinateSystemOffset),
            ReadViewCoordinateSystem(payload, row + SecondViewCoordinateSystemOffset), scale)
        {
            FirstPlanarBounds = ReadViewPlanarBounds(payload, row + FirstViewPlanarBoundsOffset),
            SecondPlanarBounds = ReadViewPlanarBounds(payload, row + SecondViewPlanarBoundsOffset),
            ModelObjectGuid = modelObjectGuid == Guid.Empty ? null : modelObjectGuid,
            Field353 = ReadViewPosition(payload, row + FirstViewPositionOffset),
            Field1337 = ReadViewPosition(payload, row + SecondViewPositionOffset),
            StoredShorteningGap = Bytes.F64(payload, row + ViewShorteningGapOffset),
        };
    }

    internal static DrawingViewCoordinateSystem ReadCoordinateSystem(ReadOnlySpan<byte> payload, long offset, string name)
    {
        const int pointLength = 3 * sizeof(double);
        return new DrawingViewCoordinateSystem(ReadFinitePoint(payload, offset, name),
            ReadFinitePoint(payload, offset + pointLength, name), ReadFinitePoint(payload, offset + 2 * pointLength, name));
    }

    internal static DrawingPoint3D ReadFinitePoint(ReadOnlySpan<byte> payload, long offset, string name) =>
        new(ReadFiniteCoordinate(payload, offset, name), ReadFiniteCoordinate(payload, offset + sizeof(double), name),
            ReadFiniteCoordinate(payload, offset + 2 * sizeof(double), name));

    internal static double ReadFiniteCoordinate(ReadOnlySpan<byte> payload, long offset, string name)
    {
        double coordinate = Bytes.F64(payload, offset);
        if (!double.IsFinite(coordinate)) throw FormatError.At($"{name} must be finite", offset);
        return coordinate;
    }

    private static DrawingViewCoordinateSystem? ReadViewCoordinateSystem(ReadOnlySpan<byte> payload, long offset)
    {
        var frame = ReadCoordinateSystem(payload, offset, "drawing view coordinate");
        return frame == default ? null : frame;
    }

    private static DrawingPoint2D ReadViewPosition(ReadOnlySpan<byte> payload, long offset) =>
        new(ReadFiniteViewCoordinate(payload, offset), ReadFiniteViewCoordinate(payload, offset + sizeof(double)));

    private static DrawingPlanarBounds? ReadViewPlanarBounds(ReadOnlySpan<byte> payload, long offset)
    {
        long maxXOffset = offset + sizeof(double);
        long maxYOffset = offset + 3 * sizeof(double);
        double minX = ReadFiniteViewCoordinate(payload, offset);
        double maxX = ReadFiniteViewCoordinate(payload, maxXOffset);
        double minY = ReadFiniteViewCoordinate(payload, offset + 2 * sizeof(double));
        double maxY = ReadFiniteViewCoordinate(payload, maxYOffset);
        if (maxX < minX) throw FormatError.At("drawing view maximum X precedes minimum X", maxXOffset);
        if (maxY < minY) throw FormatError.At("drawing view maximum Y precedes minimum Y", maxYOffset);

        var bounds = new DrawingPlanarBounds(minX, maxX, minY, maxY);
        return bounds == default ? null : bounds;
    }

    private static double ReadFiniteViewCoordinate(ReadOnlySpan<byte> payload, long offset) =>
        ReadFiniteCoordinate(payload, offset, "drawing view coordinate");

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
