using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingGridTests
{
    private const int GridOrdinal = 11;
    private const int LineOrdinal = 23;
    private const int GridSize = 240;
    private const int LineSize = 296;

    [Fact]
    public void ReadsGridsAndLineLinksInFileOrder()
    {
        Guid gridGuid = Guid.Parse("01234567-89ab-cdef-9012-3456789abcde");
        Guid lineGuid = Guid.Parse("10325476-98ba-dcfe-0123-456789abcdef");
        byte[] grid = new byte[GridSize + 1];
        Concat([4], Le32(275), Le32(743), Le32(17)).CopyTo(grid, 0);
        gridGuid.ToByteArray(bigEndian: true).CopyTo(grid, 157);
        Le32(205).CopyTo(grid, 173);
        var drawing = Open(Section(GridSize, grid), Section(LineSize, Line(816, lineGuid, 205, 206),
            Line(815, Guid.Empty, 206, 0)));

        Assert.Equal(new DrawingGrid(RowOffset(GridOrdinal), 743, 17, gridGuid, 205), Assert.Single(drawing.ReadGrids()));
        long firstLineOffset = RowOffset(LineOrdinal) + grid.Length;
        Assert.Equal([new DrawingGridLine(firstLineOffset, 816, 17, 743, lineGuid, 205, 206),
            new DrawingGridLine(firstLineOffset + LineSize + 1, 815, 17, 743, Guid.Empty, 206, 0)], drawing.ReadGridLines());
    }

    [Fact]
    public void EmptySectionsYieldNoDrawingGridRecords()
    {
        var drawing = Open(Section(GridSize), Section(LineSize));
        Assert.Empty(drawing.ReadGrids());
        Assert.Empty(drawing.ReadGridLines());
    }

    [Fact]
    public void InvalidGridWidthReportsTheWidthField()
    {
        var drawing = Open(Section(GridSize - 1), Section(LineSize));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadGrids().ToArray());
        Assert.Equal(RowOffset(GridOrdinal) - 4L, error.Data["Offset"]);
    }

    [Fact]
    public void InvalidGridLineTypeReportsTheTypeField()
    {
        byte[] line = Line(815, Guid.Empty, 0, 0);
        Le32(301).CopyTo(line, 1);
        var drawing = Open(Section(GridSize), Section(LineSize, line));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadGridLines().ToArray());
        Assert.Equal(RowOffset(LineOrdinal) + 1L, error.Data["Offset"]);
    }

    [Fact]
    public void ReadsInterleavedGridLineCoordinates()
    {
        byte[] line = Line(815, Guid.Empty, 0, 0);
        double[] coordinates = [3, -12, 410, 31, 14, 18];
        for (int i = 0; i < coordinates.Length; i++)
            Le64(BitConverter.DoubleToUInt64Bits(coordinates[i])).CopyTo(line, 209 + i * sizeof(double));

        var drawing = Open(Section(GridSize), Section(LineSize, line));
        DrawingGridLine row = Assert.Single(drawing.ReadGridLines());
        Assert.Equal(new DrawingPoint3D(3, -12, 14), row.Field209);
        Assert.Equal(new DrawingPoint3D(410, 31, 18), row.Field225);
    }

    [Fact]
    public void NonFiniteGridLineCoordinateReportsItsOffset()
    {
        byte[] line = Line(815, Guid.Empty, 0, 0);
        Le64(BitConverter.DoubleToUInt64Bits(double.NaN)).CopyTo(line, 249);
        var drawing = Open(Section(GridSize), Section(LineSize, line));

        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadGridLines().ToArray());
        Assert.Equal(RowOffset(LineOrdinal) + 249L, error.Data["Offset"]);
    }

    [Fact]
    public void ReadsGridLineAppearanceCodes()
    {
        byte[] line = Line(815, Guid.Empty, 0, 0);
        Le32(4).CopyTo(line, 65);
        Le32(0xff123456u).CopyTo(line, 69);

        var drawing = Open(Section(GridSize), Section(LineSize, line));
        DrawingGridLine gridLine = Assert.Single(drawing.ReadGridLines());
        Assert.Equal(4u, gridLine.LineTypeCode);
        Assert.Equal(0xff123456u, gridLine.ColorCode);
    }

    private static DrawingDocument Open(byte[] grid, byte[] lines)
    {
        byte[][] sections = Enumerable.Repeat(Section(7), LineOrdinal + 1).ToArray();
        sections[GridOrdinal] = grid;
        sections[LineOrdinal] = lines;
        byte[] payload = Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0], Concat(sections));
        return Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
    }

    private static int RowOffset(int ordinal) => 26 + 7 + (ordinal + 1) * 8;

    private static byte[] Section(int width, params byte[][] rows) => Concat(Le32(rows.Length), Le32(width), Concat(rows));

    private static byte[] Line(uint id, Guid guid, uint firstTextId, uint secondTextId)
    {
        var line = new byte[LineSize + 1];
        Concat([4], Le32(302), Le32(id), Le32(17), Le32(743)).CopyTo(line, 0);
        Le32(firstTextId).CopyTo(line, 93);
        Le32(secondTextId).CopyTo(line, 113);
        guid.ToByteArray(bigEndian: true).CopyTo(line, 177);
        return line;
    }
}
