using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingDimensionTests
{
    private const int DimensionSize = 1496;
    private const int SetSize = 144;
    private const int LinkSize = 28;
    private const int DimensionRowOffset = 26 + 7 + 2 * 8;

    [Fact]
    public void ReadsDimensionsAndTheirSetTextAndModelObjectLinks()
    {
        Guid guid = Guid.Parse("01234567-89ab-cdef-9012-3456789abcde");
        byte[] dimensions = Section(DimensionSize, DimensionRow(57, 93, 12, 45), DimensionRow(56, 93, 0, 0));
        byte[] sets = Section(SetSize, Concat([4], Le32(257), Le32(93), Le32(8), new byte[132]));
        byte[] text = Section(45, TextRow(12, 0, 2, Ascii("<Mark/>"))[..46], TextRow(45, 0, 3, Ascii("<DimensionMark/>"))[..46]);
        byte[] links = Section(LinkSize, Concat([4], Le32(70), Le32(93), Le32(57), guid.ToByteArray(bigEndian: true)));
        var drawing = Open((1, dimensions), (2, sets), (17, text), (27, links));

        var firstPoint = new DrawingPoint3D(-14.25, 20.5, 7);
        var secondPoint = new DrawingPoint3D(80, 22, -3);
        var direction = new DrawingPoint3D(0, 1, 0);
        var referencePoint = new DrawingPoint3D(-3, 8, 5);
        long setRow = DimensionRowOffset + dimensions.Length;
        long linkRow = DimensionRowOffset + 26 * 8 + dimensions.Length + sets.Length + text.Length - 3 * 8;
        DrawingDimension[] expected =
        [
            new(DimensionRowOffset, 57, 8, 93, firstPoint, secondPoint, direction, 12, 45),
            new(DimensionRowOffset + DimensionSize + 1, 56, 8, 93, firstPoint, secondPoint, direction, 0, 0),
        ];
        Assert.Equal(expected.Select(row => row with { StoredSetReferencePoint = referencePoint, PaperLineOffset = -3 }),
            drawing.ReadDimensions());
        Assert.Equal(new DrawingDimensionSet(setRow, 93, 8), Assert.Single(drawing.ReadDimensionSets()));
        Assert.Equal(new DrawingDimensionModelObjectLink(linkRow, 70, 93, 57, guid),
            Assert.Single(drawing.ReadDimensionModelObjectLinks()));
        Assert.Equal([12u, 45u], drawing.ReadTextSection().Chains.Select(chain => chain.HeadId));
    }

    [Fact]
    public void EmptyDimensionSectionsReturnNoRows()
    {
        var drawing = Open((1, Section(DimensionSize)), (2, Section(SetSize)), (27, Section(LinkSize)));
        Assert.Empty(drawing.ReadDimensions());
        Assert.Empty(drawing.ReadDimensionSets());
        Assert.Empty(drawing.ReadDimensionModelObjectLinks());
    }

    [Fact]
    public void InvalidDimensionTypeReportsTheTagOffset()
    {
        byte[] row = DimensionRow(57, 93, 0, 0);
        row[1] = 0;
        row[2] = 0;
        var drawing = Open((1, Section(DimensionSize, row)));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadDimensions().ToArray());
        Assert.Equal(DimensionRowOffset + 1L, error.Data["Offset"]);
    }

    [Fact]
    public void NonFiniteDimensionCoordinateReportsTheFieldOffset()
    {
        byte[] row = DimensionRow(57, 93, 0, 0);
        Double(double.NaN).CopyTo(row, 57);
        var drawing = Open((1, Section(DimensionSize, row)));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadDimensions().ToArray());
        Assert.Equal(DimensionRowOffset + 57L, error.Data["Offset"]);
    }

    [Fact]
    public void NonFinitePaperLineOffsetReportsTheFieldOffset()
    {
        byte[] row = DimensionRow(57, 93, 0, 0);
        Double(double.PositiveInfinity).CopyTo(row, 193);
        var drawing = Open((1, Section(DimensionSize, row)));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadDimensions().ToArray());
        Assert.Equal(DimensionRowOffset + 193L, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(8, -3.5)]
    [InlineData(0.125, -3.5)]
    [InlineData(1, 17.5)]
    public void CalculatesTheLinePointForBothStoredScaleConventions(double scale, double expectedY)
    {
        var drawing = Open((1, Section(DimensionSize, DimensionRow(57, 93, 0, 0))));
        var dimension = Assert.Single(drawing.ReadDimensions());
        var view = new DrawingViewGeometry(new DrawingView(0, 2, 8), null, null, scale);

        Assert.Equal(new DrawingPoint3D(-14.25, expectedY, 7), dimension.GetLinePoint(view));
    }

    [Fact]
    public void RejectsMismatchedViewsAndUnrepresentableLinePoints()
    {
        var drawing = Open((1, Section(DimensionSize, DimensionRow(57, 93, 0, 0))));
        var dimension = Assert.Single(drawing.ReadDimensions());
        var view = new DrawingViewGeometry(new DrawingView(0, 2, 8), null, null, 8);

        Assert.Throws<ArgumentException>(() => dimension.GetLinePoint(view with { View = new DrawingView(0, 3, 9) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => dimension.GetLinePoint(view with { StoredScale = 0 }));
        Assert.Throws<InvalidOperationException>(() => dimension.GetLinePoint(view with { StoredScale = double.Epsilon }));
    }

    [Fact]
    public void InvalidDimensionModelLinkWidthReportsTheWidthField()
    {
        var drawing = Open((27, Section(LinkSize - 1)));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadDimensionModelObjectLinks().ToArray());
        Assert.Equal(DimensionRowOffset + 26 * 8 - 4L, error.Data["Offset"]);
    }

    private static DrawingDocument Open(params (int Ordinal, byte[] Bytes)[] sections)
    {
        byte[][] content = Enumerable.Repeat(Section(7), 28).ToArray();
        foreach (var (ordinal, bytes) in sections) content[ordinal] = bytes;
        byte[] payload = Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0], Concat(content));
        return Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
    }

    private static byte[] Section(int width, params byte[][] rows) => Concat(Le32(rows.Length), Le32(width), Concat(rows));

    private static byte[] DimensionRow(uint id, uint setId, uint markHead, uint dimensionMarkHead)
    {
        var row = new byte[DimensionSize + 1];
        Concat([4], Le32(256), Le32(id), Le32(8), Le32(setId)).CopyTo(row, 0);
        Concat(Double(-14.25), Double(20.5), Double(7), Double(80), Double(22), Double(-3)).CopyTo(row, 25);
        Concat(Double(-3), Double(8), Double(5)).CopyTo(row, 121);
        Double(1).CopyTo(row, 177);
        Double(-3).CopyTo(row, 193);
        Concat(Le32(markHead), Le32(dimensionMarkHead)).CopyTo(row, 1081);
        return row;
    }

    private static byte[] Double(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
