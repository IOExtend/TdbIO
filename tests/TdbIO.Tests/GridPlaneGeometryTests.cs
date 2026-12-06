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
        Assert.Null(plane.SecondLength);
        Assert.Null(plane.GridId);
        Assert.Equal(3, document.ReadTables()[2].AsCoordsysAxes().Count);
    }

    [Fact]
    public void ReadsTheSecondLengthFromTheActivePlaneExtentRow()
    {
        var document = Open(Origins(Row(CoordinateSystem(81, 250))), Axes(Row(Direction(250))),
            Extents(Row(Extent(81, 30), 0x0C), Row(Extent(81, 48))));

        Assert.Equal(48, Assert.Single(document.ReadGridPlaneGeometry()).SecondLength);
    }

    [Theory]
    [InlineData(0x0C, 7, 101)]
    [InlineData(0x04, 2, 101)]
    [InlineData(0x04, 7, null)]
    public void ResolvesAUniqueActiveGridOwner(byte otherMarker, uint otherType, int? expected)
    {
        var document = Open(Origins(Row(CoordinateSystem(81, 250))), Axes(Row(Direction(250))),
            additionalSections:
            [
                Db1Section(1, 72, [1], Row(Object(101, 7)), Row(Object(102, otherType)), Row(Object(103, 7), 0x0C)),
                Db1Section(16, 60, [1], Row(Relation(301, 7, 101, 81)), Row(Relation(302, 7, 101, 81)),
                    Row(Relation(303, 7, 102, 81), otherMarker), Row(Relation(304, 7, 103, 81)),
                    Row(Relation(305, 8, 102, 81)), Row(Relation(306, 7, 81, 102))),
            ]);

        Assert.Equal(expected, Assert.Single(document.ReadGridPlaneGeometry()).GridId);

        static byte[] Object(uint id, uint type) => Concat(Le32(id), new byte[24], Le32(type), new byte[40]);
        static byte[] Relation(uint id, uint type, uint from, uint to) =>
            Concat(Le32(id), Le32(type), Le32(from), Le32(to), new byte[44]);
    }

    [Fact]
    public void ReadsThePlanAxisWithSavedExtensions()
    {
        var extensions = new GridPlaneExtensions(2.5, 3.5, 5.5, 6.5);
        var document = Open(Origins(Row(CoordinateSystem(81, 250))), Axes(Row(Direction(250, -0.8))),
            extensions: extensions);

        var plane = Assert.Single(document.ReadGridPlaneGeometry());
        Assert.Equal(extensions, plane.Extensions);
        Assert.Equal((new ModelVector3D(4.5, -12, 12.5), new ModelVector3D(-11.5, 0, 12.5)), plane.GetPlanAxis());
        Assert.Null((plane with { Axes = plane.Axes with { SecondDirection = new(0, 1, 0) } }).GetPlanAxis());
    }

    [Fact]
    public void ReadsRectangularGridsWithPlacementAndSavedMemberPlanes()
    {
        var document = Open(Origins(Row(CoordinateSystem(81, 250)), Row(CoordinateSystem(101, 401))),
            Axes(Row(Direction(250)), Row(Direction(401, -0.8))),
            additionalSections:
            [
                Db1Section(14, GridDefinitionRow.ExpectedRowSize, [1], Row(Definition(102)), Row(Definition(101))),
                Db1Section(1, 72, [1], Row(Concat(Le32(101), new byte[24], Le32(7), new byte[40]))),
                Db1Section(16, 60, [1], Row(Concat(Le32(301), Le32(7), Le32(101), Le32(81), new byte[44]))),
            ]);

        Assert.Collection(document.ReadRectangularGridGeometry(),
            grid =>
            {
                Assert.Equal(102, grid.Definition.Id);
                Assert.Null(grid.CoordinateSystem);
                Assert.Null(grid.Axes);
                Assert.Empty(grid.Planes);
            },
            grid =>
            {
                Assert.Equal(101, grid.Definition.Id);
                Assert.Equal(new CoordsysRow(101, 401, 4.5, -12, 7, 20), grid.CoordinateSystem);
                Assert.Equal(new CoordsysAxesRow(401, new(-0.8, 0.6, 0), new(0, 0, 1)), grid.Axes);
                Assert.Equal(Assert.Single(document.ReadGridPlaneGeometry()), Assert.Single(grid.Planes));
            });

        static byte[] Definition(uint id) => Concat(Le32(id), new byte[GridDefinitionRow.ExpectedRowSize - 4]);
    }

    [Fact]
    public void InvalidGridExtensionReportsItsOffset()
    {
        var document = Open(Origins(Row(CoordinateSystem(81, 250))), Axes(Row(Direction(250))),
            extensions: new(0, 0, double.NaN, 0));
        var error = Assert.Throws<InvalidDataException>(() => document.ReadGridPlaneGeometry());
        Assert.Equal(document.ReadTables()[3].Rows[0].Offset + 57, error.Offset);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.PositiveInfinity)]
    public void InvalidSecondLengthReportsTheExtentFieldOffset(double length)
    {
        var document = Open(Origins(Row(CoordinateSystem(81, 250))), Axes(Row(Direction(250))), Extents(Row(Extent(81, length))));

        var error = Assert.Throws<InvalidDataException>(() => document.ReadGridPlaneGeometry());
        Assert.Equal(document.ReadTables()[3].Rows[0].Offset + 265, error.Data["Offset"]);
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

    [Theory]
    [InlineData(3, "coordinate system")]
    [InlineData(47, "coordinate system directions")]
    [InlineData(138, "grid plane extent")]
    public void RejectsUnexpectedGridCoordinateRowSizesAtTheTableOffset(int key, string name)
    {
        var wrong = Db1Section(key, 4, [1], Row(Le32(81)));
        var document = Open(
            key == 3 ? wrong : Origins(Row(CoordinateSystem(81, 250))),
            key == 47 ? wrong : Axes(Row(Direction(250))),
            key == 138 ? wrong : Extents());

        var table = Assert.Single(document.ReadTables(), section => section.Key == key);
        var error = Assert.Throws<InvalidDataException>(() => document.ReadGridPlaneGeometry());
        Assert.Equal(table.Offset, error.Offset);
        Assert.Contains($"the {name} table has rows of 4 bytes", error.Message);
    }

    [Fact]
    public void NoGridLabelsReturnsNoPlaneGeometry()
    {
        var document = Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]), Origins(), Axes()));
        Assert.Empty(document.ReadGridPlaneGeometry());
    }

    [Fact]
    public void IntersectsAVerticalPlaneInATranslatedView()
    {
        var view = new DrawingViewCoordinateSystem(new(1, 2, 3), new(2, 2, 3), new(1, 3, 3));
        var plane = Plane(5, 0, 0, new(0, 1, 0), new(0, 0, 1));

        Assert.Equal(new DrawingLineSegment(new(4, -3), new(4, 2)),
            plane.IntersectView(view, new DrawingPlanarBounds(0, 6, -3, 2)));
        Assert.Null(plane.IntersectView(view, new DrawingPlanarBounds(0, 3, -3, 2)));
    }

    [Fact]
    public void ClipsAnObliqueIntersectionAndPreservesCornerTangency()
    {
        var view = new DrawingViewCoordinateSystem(default, new(1, 0, 0), new(0, 1, 0));
        var bounds = new DrawingPlanarBounds(0, 3, 0, 2);
        var diagonal = Plane(0, 4, 0, new(1, -1, 0), new(0, 0, 1));
        var tangent = Plane(0, 0, 0, new(1, -1, 0), new(0, 0, 1));

        Assert.Equal(new DrawingLineSegment(new(2, 2), new(3, 1)), diagonal.IntersectView(view, bounds));
        Assert.Equal(new DrawingLineSegment(default, default), tangent.IntersectView(view, bounds));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void ParallelPlanesHaveNoUniqueIntersection(double z)
    {
        var view = new DrawingViewCoordinateSystem(default, new(1, 0, 0), new(0, 1, 0));
        var plane = Plane(0, 0, z, new(1, 0, 0), new(0, 1, 0));

        Assert.Null(plane.IntersectView(view, new DrawingPlanarBounds(-1, 1, -1, 1)));
    }

    [Fact]
    public void ReversedClippingBoundsAreRejected()
    {
        var view = new DrawingViewCoordinateSystem(default, new(1, 0, 0), new(0, 1, 0));
        var plane = Plane(0, 0, 0, new(1, 0, 0), new(0, 0, 1));

        Assert.Throws<ArgumentOutOfRangeException>(() => plane.IntersectView(view, new DrawingPlanarBounds(3, 2, 0, 1)));
    }

    [Fact]
    public void ClipsToBothSavedSpansAndTheView()
    {
        var view = new DrawingViewCoordinateSystem(default, new(1, 0, 0), new(0, 1, 0));
        var bounds = new DrawingPlanarBounds(0, 10, -5, 3);
        var plane = Plane(4, 2, -1, new(0, 1, 0), new(0, 0, 1));
        plane = plane with { CoordinateSystem = plane.CoordinateSystem with { Length = 2 }, SecondLength = 3 };

        Assert.Equal(new DrawingLineSegment(new(4, -5), new(4, 3)), plane.IntersectView(view, bounds));
        Assert.Equal(new DrawingLineSegment(new(4, 2), new(4, 3)), plane.IntersectFiniteView(view, bounds));
        Assert.Null((plane with { SecondLength = 0.5 }).IntersectFiniteView(view, bounds));
        Assert.Throws<InvalidOperationException>(() => (plane with { SecondLength = null }).IntersectFiniteView(view, bounds));
    }

    [Fact]
    public void ClipsFiniteGeometryInAnObliquePlaneBasis()
    {
        var view = new DrawingViewCoordinateSystem(new(0, 0, 3), new(1, 0, 3), new(0, 1, 3));
        var bounds = new DrawingPlanarBounds(-5, 5, -5, 5);
        var plane = Plane(0, 0, 0, new(1, 0, 1), new(0, 1, 1));
        plane = plane with { CoordinateSystem = plane.CoordinateSystem with { Length = 2 }, SecondLength = 2 };

        var line = Assert.IsType<DrawingLineSegment>(plane.IntersectFiniteView(view, bounds));
        Assert.Equal(1, line.Start.X, 12);
        Assert.Equal(2, line.Start.Y, 12);
        Assert.Equal(2, line.End.X, 12);
        Assert.Equal(1, line.End.Y, 12);
    }

    [Fact]
    public void ResolvesTheFinitePerimeterInTheSavedModelFrame()
    {
        var plane = Plane(4, 2, -1, new(1, 0, 1), new(0, 2, 1));
        plane = plane with
        {
            CoordinateSystem = plane.CoordinateSystem with { Length = 3 },
            SecondLength = 5,
            Extensions = new(1, 2, 3, 4),
        };

        Assert.Equal((new ModelVector3D(4, 2, -1), new ModelVector3D(7, 2, 2),
            new ModelVector3D(7, 12, 7), new ModelVector3D(4, 12, 4)), plane.GetBoundary());
    }

    [Fact]
    public void MissingOrDegeneratePlaneSpansHaveNoFinitePerimeter()
    {
        var plane = Plane(4, 2, -1, new(1, 0, 0), new(0, 1, 0));

        Assert.Null(plane.GetBoundary());
        Assert.Null((plane with { SecondLength = 0 }).GetBoundary());
        Assert.Null((plane with { SecondLength = double.PositiveInfinity }).GetBoundary());
        Assert.Null((plane with { SecondLength = 8, Axes = plane.Axes with { SecondDirection = new(-1, 0, 0) } }).GetBoundary());
        Assert.Null((plane with { SecondLength = 8, CoordinateSystem = plane.CoordinateSystem with { X = 1e300 } }).GetBoundary());
    }

    private static GridPlaneGeometry Plane(double x, double y, double z, ModelVector3D first, ModelVector3D second) =>
        new(81, "X1", new CoordsysRow(81, 250, x, y, z, 20), new CoordsysAxesRow(250, first, second));

    private static Db1Document Open(byte[] origins, byte[] axes, byte[]? extents = null,
        GridPlaneExtensions extensions = default, params byte[][] additionalSections)
    {
        byte[] unkeyed = Db1Section(null, 4, [1]);
        byte[] labels = Db1Section(139, 100, [1], Row(Concat(Le32(81), Ascii("X1"), new byte[34],
            Double(extensions.Left), Double(extensions.Right), Double(extensions.Below), Double(extensions.Above), new byte[28])));
        byte[][] geometrySections = extents is null
            ? [unkeyed, origins, axes, labels]
            : [unkeyed, origins, axes, extents, labels];
        return Db1Document.Create(Db1TablesPayload([.. geometrySections, .. additionalSections]));
    }

    private static byte[] Origins(params (byte Marker, byte[] Body, int A, int B)[] rows) => Db1Section(3, 40, [1], rows);

    private static byte[] Axes(params (byte Marker, byte[] Body, int A, int B)[] rows) => Db1Section(47, 52, [1], rows);

    private static byte[] Extents(params (byte Marker, byte[] Body, int A, int B)[] rows) => Db1Section(138, 276, [1], rows);

    private static byte[] Extent(uint id, double length) => Concat(Le32(id), new byte[260], Double(length), new byte[4]);

    private static (byte Marker, byte[] Body, int A, int B) Row(byte[] body, byte marker = 4) => (marker, body, 1, 2);

    private static byte[] CoordinateSystem(uint id, uint attrId) =>
        Concat(Le32(id), Le32(attrId), Double(4.5), Double(-12), Double(7), Double(20));

    private static byte[] Direction(uint id, double x = 0.8) =>
        Concat(Double(x), Double(0.6), Double(0), Double(0), Double(0), Double(1), Le32(id));

    private static byte[] Double(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
