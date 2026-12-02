using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class GridPlaneGeometryTests
{
    [Fact]
    public void ResolvesThePlaneOriginAndBothDirectionsFromActiveRows()
    {
        var document = Open(
            Origins(Row(CoordinateSystem(81, 250)), Row(CoordinateSystem(81, 400), 0x0C)),
            Axes(Row(Direction(400)), Row(Direction(250, -0.8)), Row(Direction(250), 0x0C)));

        GridPlaneGeometry plane = Assert.Single(document.ReadGridPlaneGeometry());
        Assert.Equal(81, plane.Id);
        Assert.Equal("X1", plane.Label);
        Assert.Equal(new CoordsysRow(81, 250, 4.5, -12, 7, 20), plane.CoordinateSystem);
        Assert.Equal(new CoordsysAxesRow(250, new(-0.8, 0.6, 0), new(0, 0, 1)), plane.Axes);
        Assert.Equal(3, document.ReadTables()[2].AsCoordsysAxes().Count);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void MissingOrAmbiguousCoordinatesReportTheReferenceOffset(bool isDirection, bool duplicate)
    {
        var origin = Row(CoordinateSystem(81, 250));
        var axes = Row(Direction(250));
        var document = isDirection
            ? Open(Origins(origin), duplicate ? Axes(axes, axes) : Axes())
            : Open(duplicate ? Origins(origin, origin) : Origins(), Axes(axes));
        var sections = document.ReadTables();
        long offset = isDirection ? sections[1].Rows[0].Offset + 5 : sections[3].Rows[0].Offset + 1;

        var error = Assert.Throws<InvalidDataException>(() => document.ReadGridPlaneGeometry());
        Assert.Equal(offset, error.Data["Offset"]);
        Assert.Contains(duplicate ? "ambiguous" : "no coordinate system", error.Message);
    }

    [Fact]
    public void NonFiniteDirectionReportsTheComponentOffset()
    {
        var document = Open(Origins(Row(CoordinateSystem(81, 250))), Axes(Row(Direction(250, double.NaN))));

        var error = Assert.Throws<InvalidDataException>(() => document.ReadGridPlaneGeometry());
        Assert.Equal(document.ReadTables()[2].Rows[0].Offset + 1, error.Data["Offset"]);
    }

    [Fact]
    public void NoGridLabelsReturnsNoPlaneGeometry()
    {
        var document = Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]), Origins(), Axes()));
        Assert.Empty(document.ReadGridPlaneGeometry());
    }

    private static Db1Document Open(byte[] origins, byte[] axes) =>
        Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]), origins, axes,
            Db1Section(139, 100, [1], Row(Concat(Le32(81), Ascii("X1"), new byte[94])))));

    private static byte[] Origins(params (byte Marker, byte[] Body, int A, int B)[] rows) => Db1Section(3, 40, [1], rows);

    private static byte[] Axes(params (byte Marker, byte[] Body, int A, int B)[] rows) => Db1Section(47, 52, [1], rows);

    private static (byte Marker, byte[] Body, int A, int B) Row(byte[] body, byte marker = 4) => (marker, body, 1, 2);

    private static byte[] CoordinateSystem(uint id, uint attrId) =>
        Concat(Le32(id), Le32(attrId), Double(4.5), Double(-12), Double(7), Double(20));

    private static byte[] Direction(uint id, double x = 0.8) =>
        Concat(Double(x), Double(0.6), Double(0), Double(0), Double(0), Double(1), Le32(id));

    private static byte[] Double(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
