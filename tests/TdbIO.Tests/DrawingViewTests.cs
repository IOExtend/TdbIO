using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingViewTests
{
    private const int ViewSectionOffset = 26 + 7 + 4 * 8;
    private const int ViewRowOffset = ViewSectionOffset + 8;
    private const int MarkSectionOffset = ViewRowOffset + 4741 + 8;
    private const int MarkRowOffset = MarkSectionOffset + 8;
    private const int ViewShorteningRowSize = 32;
    private const int ViewShorteningRowOffset = ViewRowOffset + 4741 + 4 * 8;
    private const int ViewPlacementRowSize = 60;
    private const int ViewPlacementRowOffset = 26 + 7 + 46 * 8;

    [Fact]
    public void ReadsTheViewAndItsStoredMarkTextLinks()
    {
        var drawing = Open(WithViewAndMark());

        DrawingView view = Assert.Single(drawing.ReadViews());
        Assert.Equal(new DrawingView(ViewRowOffset, 784, 202), view);
        DrawingMarkTextLink[] links = drawing.ReadMarkTextLinks().ToArray();
        Assert.Equal(
            [new DrawingMarkTextLink(MarkRowOffset, 409, 877, 202, 501),
             new DrawingMarkTextLink(MarkRowOffset, 413, 877, 202, 502),
             new DrawingMarkTextLink(MarkRowOffset, 417, 877, 202, 502),
             new DrawingMarkTextLink(MarkRowOffset, 429, 877, 202, 501),
             new DrawingMarkTextLink(MarkRowOffset, 433, 877, 202, 0)],
            links);
        var text = drawing.ReadTextSection().Chains.ToDictionary(chain => chain.HeadId);
        Assert.Equal(Ascii("<Mark/>"), text[links[0].TextHeadId].Text.ToArray());
        Assert.Empty(text[links[1].TextHeadId].Text.ToArray());
    }

    [Fact]
    public void ReadsNonzeroViewLabelLinksInFieldOrder()
    {
        byte[] payload = WithViewAndMark();
        Le32(501).CopyTo(payload, ViewRowOffset + 2793);
        Le32(502).CopyTo(payload, ViewRowOffset + 2801);
        Le32(501).CopyTo(payload, ViewRowOffset + 2805);
        var drawing = Open(payload);
        var view = Assert.Single(drawing.ReadViews());

        DrawingViewLabelLink[] links = drawing.ReadViewLabelLinks().ToArray();
        Assert.Equal(
            [new DrawingViewLabelLink(view, 2793, 501), new DrawingViewLabelLink(view, 2801, 502),
             new DrawingViewLabelLink(view, 2805, 501)], links);
        var text = drawing.ReadTextSection().Chains.ToDictionary(chain => chain.HeadId);
        Assert.Equal(Ascii("<Mark/>"), text[links[0].TextHeadId].Text.ToArray());
    }

    [Theory]
    [InlineData(12.5)]
    [InlineData(0.1)]
    public void ReadsBothCoordinateSystemsAndTheStoredScale(double scale)
    {
        byte[] payload = WithViewAndMark();
        WriteViewNumbers(payload, 49, [4, 5, 6, 4, 6, 6, 3, 5, 6]);
        WriteViewNumbers(payload, 169, [40, 50, 60, 41, 50, 60, 40, 50, 61]);
        WriteViewNumbers(payload, 121, [-5.25, 15.5, -4, 9.5]);
        WriteViewNumbers(payload, 241, [-2, 5, -8, -3]);
        WriteViewNumbers(payload, 385, [scale]);
        var drawing = Open(payload);

        DrawingViewGeometry geometry = Assert.Single(drawing.ReadViewGeometry());
        Assert.Equal(new DrawingView(ViewRowOffset, 784, 202), geometry.View);
        Assert.Equal(new DrawingViewCoordinateSystem(new(4, 5, 6), new(4, 6, 6), new(3, 5, 6)),
            geometry.FirstCoordinateSystem);
        Assert.Equal(new DrawingViewCoordinateSystem(new(40, 50, 60), new(41, 50, 60), new(40, 50, 61)),
            geometry.SecondCoordinateSystem);
        Assert.Equal(new DrawingPlanarBounds(-5.25, 15.5, -4, 9.5), geometry.FirstPlanarBounds);
        Assert.Equal(new DrawingPlanarBounds(-2, 5, -8, -3), geometry.SecondPlanarBounds);
        Assert.Equal(scale, geometry.StoredScale);
    }

    [Fact]
    public void AllZeroCoordinateSystemsAreUnspecified()
    {
        byte[] payload = WithViewAndMark();
        WriteViewNumbers(payload, 385, [1]);

        DrawingViewGeometry geometry = Assert.Single(Open(payload).ReadViewGeometry());
        Assert.Null(geometry.FirstCoordinateSystem);
        Assert.Null(geometry.SecondCoordinateSystem);
        Assert.Null(geometry.FirstPlanarBounds);
        Assert.Null(geometry.SecondPlanarBounds);
        Assert.Null(geometry.ModelObjectGuid);
        Assert.Equal(new DrawingPoint2D(0, 0), geometry.Field353);
        Assert.Equal(new DrawingPoint2D(0, 0), geometry.Field1337);
        Assert.Equal(0, geometry.StoredShorteningGap);
        Assert.Equal(1, geometry.StoredScale);
    }

    [Fact]
    public void ReadsTheModelObjectGuidAndBothStoredPositionPairs()
    {
        byte[] payload = WithViewAndMark();
        Guid guid = Guid.Parse("01234567-89ab-cdef-9012-3456789abcde");
        guid.ToByteArray(bigEndian: true).CopyTo(payload, ViewRowOffset + 25);
        WriteViewNumbers(payload, 353, [-7.5, 140]);
        WriteViewNumbers(payload, 385, [20]);
        WriteViewNumbers(payload, 1337, [63.25, -4]);

        DrawingViewGeometry geometry = Assert.Single(Open(payload).ReadViewGeometry());

        Assert.Equal(guid, geometry.ModelObjectGuid);
        Assert.Equal(new DrawingPoint2D(-7.5, 140), geometry.Field353);
        Assert.Equal(geometry.Field353, geometry.PaperOrigin);
        Assert.Equal(new DrawingPoint2D(63.25, -4), geometry.Field1337);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(0.05)]
    public void PlacesViewPointsOnPaperUsingBothScaleConventions(double scale)
    {
        byte[] payload = WithViewAndMark();
        WriteViewNumbers(payload, 353, [60, 75]);
        WriteViewNumbers(payload, 385, [scale]);
        WriteViewNumbers(payload, 1337, [10, 15]);
        DrawingViewGeometry geometry = Assert.Single(Open(payload).ReadViewGeometry());

        Assert.Equal(new DrawingPoint2D(60, 75), geometry.ToPaperPoint(default));
        Assert.Equal(new DrawingPoint2D(70, 71), geometry.ToPaperPoint(new(200, -80)));
    }

    [Fact]
    public void TransformsPlanePointsThroughTheStoredFrame()
    {
        var frame = new DrawingViewCoordinateSystem(new(30, 20, 5), new(30, 21, 5), new(30, 20, 6));

        Assert.Equal(new DrawingPoint3D(30, 22, 2), frame.TransformPlanePoint(new(2, -3)));
        Assert.Throws<InvalidOperationException>(() => frame.TransformPlanePoint(new(double.NaN, 0)));
    }

    [Fact]
    public void RejectsInvalidPaperProjection()
    {
        var geometry = new DrawingViewGeometry(default, null, null, 0);
        Assert.Throws<InvalidOperationException>(() => geometry.ToPaperPoint(default));
        Assert.Throws<InvalidOperationException>(() => (geometry with { StoredScale = 10 }).ToPaperPoint(new(double.PositiveInfinity, 0)));
    }

    [Fact]
    public void EqualEdgesPreserveAStoredZeroWidthRange()
    {
        byte[] payload = WithViewAndMark();
        WriteViewNumbers(payload, 385, [1]);
        WriteViewNumbers(payload, 121, [5, 5, -2, 3]);

        DrawingViewGeometry geometry = Assert.Single(Open(payload).ReadViewGeometry());
        Assert.Equal(new DrawingPlanarBounds(5, 5, -2, 3), geometry.FirstPlanarBounds);
        Assert.Null(geometry.SecondPlanarBounds);
    }

    [Theory]
    [InlineData(385, 0)]
    [InlineData(385, double.PositiveInfinity)]
    [InlineData(169 + 16, double.NaN)]
    [InlineData(121, double.PositiveInfinity)]
    [InlineData(129, -1)]
    [InlineData(265, -1)]
    [InlineData(361, double.NaN)]
    [InlineData(1337, double.NegativeInfinity)]
    public void InvalidViewGeometryReportsTheFieldOffset(int field, double value)
    {
        byte[] payload = WithViewAndMark();
        WriteViewNumbers(payload, 385, [1]);
        WriteViewNumbers(payload, field, [value]);
        var drawing = Open(payload);

        Assert.Single(drawing.ReadViews());
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadViewGeometry().ToArray());
        Assert.Equal(ViewRowOffset + (long)field, error.Data["Offset"]);
    }

    [Fact]
    public void EmptyViewAndMarkSectionsYieldNoRecords()
    {
        var drawing = Open(Concat(Prefix(), Le32(0), Le32(4740),
            Le32(0), Le32(7), Le32(0), Le32(584)));
        Assert.Empty(drawing.ReadViews());
        Assert.Empty(drawing.ReadViewLabelLinks());
        Assert.Empty(drawing.ReadMarkTextLinks());
    }

    [Theory]
    [InlineData(true, ViewRowOffset + 1)]
    [InlineData(false, MarkRowOffset + 1)]
    public void UnexpectedTypeReportsItsOffset(bool view, int offset)
    {
        byte[] payload = WithViewAndMark();
        payload[offset] = 0;
        var drawing = Open(payload);
        var error = Assert.Throws<InvalidDataException>(() =>
        {
            if (view) drawing.ReadViews().ToArray();
            else drawing.ReadMarkTextLinks().ToArray();
        });
        Assert.Equal((long)offset, error.Data["Offset"]);
    }

    [Fact]
    public void UnexpectedMarkWidthReportsTheWidthField()
    {
        byte[] payload = WithViewAndMark();
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(MarkSectionOffset + 4), 583);
        var error = Assert.Throws<InvalidDataException>(() => Open(payload).ReadMarkTextLinks().ToArray());
        Assert.Equal(MarkSectionOffset + 4L, error.Data["Offset"]);
    }

    [Fact]
    public void ReadsViewShorteningIntervalsInFileOrderAndThePaperGapFromTheView()
    {
        byte[] payload = WithViewShorteningRows(ViewShorteningRowSize, ShorteningRow(91, 202, 6, 7, 400, 2000),
            ShorteningRow(89, 99, 0, 0, -70.5, -42));
        WriteViewNumbers(payload, 385, [0.05]);
        WriteViewNumbers(payload, 409, [2.25]);
        var drawing = Open(payload);

        Assert.Equal(
            [new(ViewShorteningRowOffset, 91, 202, 6, 7, 400, 2000),
             new(ViewShorteningRowOffset + ViewShorteningRowSize + 1, 89, 99, 0, 0, -70.5, -42)],
            drawing.ReadViewShorteningIntervals());
        DrawingViewGeometry view = Assert.Single(drawing.ReadViewGeometry());
        Assert.Equal(202u, view.View.Number);
        Assert.Equal(0.05, view.StoredScale);
        Assert.Equal(2.25, view.StoredShorteningGap);
    }

    [Fact]
    public void EmptyViewShorteningSectionReturnsNoIntervals()
    {
        Assert.Empty(Open(WithViewShorteningRows(ViewShorteningRowSize)).ReadViewShorteningIntervals());
    }

    [Fact]
    public void UnexpectedViewShorteningWidthReportsTheWidthField()
    {
        var drawing = Open(WithViewShorteningRows(ViewShorteningRowSize - 1));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadViewShorteningIntervals().ToArray());
        Assert.Equal(ViewShorteningRowOffset - 4L, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(double.NaN, 200, 17)]
    [InlineData(100, double.PositiveInfinity, 25)]
    [InlineData(100, 90, 25)]
    public void InvalidViewShorteningBoundaryReportsItsOffset(double start, double end, int offset)
    {
        var drawing = Open(WithViewShorteningRows(ViewShorteningRowSize, ShorteningRow(91, 202, 0, 0, start, end)));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadViewShorteningIntervals().ToArray());
        Assert.Equal((long)ViewShorteningRowOffset + offset, error.Data["Offset"]);
    }

    [Fact]
    public void ReadsViewPlacementLinksInFileOrderAndPreservesUnknownFields()
    {
        byte[] tail = Enumerable.Range(1, 40).Select(i => (byte)i).ToArray();
        var drawing = Open(WithViewPlacementRows(ViewPlacementRowSize,
            PlacementRow(84, 13, 52, 1, 7, tail), PlacementRow(83, 52, 13, 3, 8, tail),
            PlacementRow(82, 90, uint.MaxValue, 0, 0, tail), PlacementRow(81, 13, 52, 22, 9, tail)));

        DrawingViewPlacementLink[] links = drawing.ReadViewPlacementLinks().ToArray();
        Assert.Equal(
            [new(ViewPlacementRowOffset, 84, 13, 52, DrawingViewPlacementDirection.PositiveY, 7, default),
             new(ViewPlacementRowOffset + 61, 83, 52, 13, DrawingViewPlacementDirection.NegativeY, 8, default),
             new(ViewPlacementRowOffset + 122, 82, 90, uint.MaxValue, DrawingViewPlacementDirection.Unspecified, 0, default),
             new(ViewPlacementRowOffset + 183, 81, 13, 52, (DrawingViewPlacementDirection)22, 9, default)],
            links.Select(link => link with { RawTail = default }));
        Assert.Equal(new uint?[] { 52, 13, null, null }, links.Select(link => link.RelatedViewNumber));
        Assert.All(links, link => Assert.Equal(tail, link.RawTail.ToArray()));
    }

    [Theory]
    [InlineData(2u, DrawingViewPlacementDirection.PositiveX)]
    [InlineData(4u, DrawingViewPlacementDirection.NegativeX)]
    public void ReadsHorizontalViewPlacementLinks(uint code, DrawingViewPlacementDirection direction)
    {
        byte[] row = PlacementRow(84, 13, 52, code, 7, new byte[40]);
        DrawingViewPlacementLink link = Assert.Single(Open(WithViewPlacementRows(ViewPlacementRowSize, row))
            .ReadViewPlacementLinks());
        Assert.Equal(direction, link.Direction);
        Assert.Equal(52u, link.RelatedViewNumber);
    }

    [Fact]
    public void EmptyViewPlacementSectionReturnsNoLinks()
    {
        Assert.Empty(Open(WithViewPlacementRows(ViewPlacementRowSize)).ReadViewPlacementLinks());
    }

    [Fact]
    public void UnexpectedViewPlacementWidthReportsTheWidthField()
    {
        var drawing = Open(WithViewPlacementRows(ViewPlacementRowSize - 1));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadViewPlacementLinks().ToArray());
        Assert.Equal(ViewPlacementRowOffset - 4L, error.Data["Offset"]);
    }

    [Fact]
    public void InvalidViewPlacementFlagReportsTheRowOffset()
    {
        byte[] row = PlacementRow(84, 13, 52, 1, 7, new byte[40]);
        row[0] = 3;
        var drawing = Open(WithViewPlacementRows(ViewPlacementRowSize, row));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadViewPlacementLinks().ToArray());
        Assert.Equal((long)ViewPlacementRowOffset, error.Data["Offset"]);
    }

    private static DrawingDocument Open(byte[] payload) =>
        Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));

    private static byte[] Prefix() => Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0],
        Concat(Enumerable.Repeat(Concat(Le32(0), Le32(7)), 4).ToArray()));

    private static byte[] WithViewPlacementRows(int width, params byte[][] rows) =>
        Concat(Prefix(), Concat(Enumerable.Repeat(Concat(Le32(0), Le32(7)), 41).ToArray()),
            Le32(rows.Length), Le32(width), Concat(rows));

    private static byte[] WithViewShorteningRows(int width, params byte[][] rows) =>
        Concat(WithViewAndMark()[..MarkSectionOffset], Concat(Enumerable.Repeat(Concat(Le32(0), Le32(7)), 2).ToArray()),
            Le32(rows.Length), Le32(width), Concat(rows));

    private static byte[] ShorteningRow(uint id, uint view, uint field9, uint field13, double start, double end) =>
        Concat([4], Le32(id), Le32(view), Le32(field9), Le32(field13),
            Le64(BitConverter.DoubleToUInt64Bits(start)), Le64(BitConverter.DoubleToUInt64Bits(end)));

    private static byte[] PlacementRow(uint id, uint view, uint related, uint direction, uint code, byte[] tail) =>
        Concat([4], Le32(id), Le32(view), Le32(related), Le32(direction), Le32(code), tail);

    private static void WriteViewNumbers(byte[] payload, int field, ReadOnlySpan<double> values)
    {
        for (int i = 0; i < values.Length; i++)
            BinaryPrimitives.WriteDoubleLittleEndian(payload.AsSpan(ViewRowOffset + field + i * sizeof(double)), values[i]);
    }

    private static byte[] WithViewAndMark()
    {
        byte[] mark = Concat([4], Le32(264), Le32(877), Le32(202), new byte[396],
            Le32(501), Le32(502), Le32(502), new byte[8], Le32(501), Le32(0), new byte[148]);
        return Concat(Prefix(), Le32(1), Le32(4740), [4], Le32(260), Le32(784), Le32(202), new byte[4728],
            Le32(0), Le32(7), Le32(1), Le32(584), mark,
            Concat(Enumerable.Repeat(Concat(Le32(0), Le32(7)), 10).ToArray()),
            Le32(2), Le32(45), TextRow(501, 0, 1, Ascii("<Mark/>"))[..46], TextRow(502, 0, 0, [])[..46]);
    }
}
