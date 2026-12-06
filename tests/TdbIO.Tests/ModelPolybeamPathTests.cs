using System.Buffers.Binary;
using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ModelPolybeamPathTests
{
    [Theory]
    [InlineData(2, 0)]
    [InlineData(2, 20)]
    [InlineData(11, 0)]
    public void RoundsTheCornerInModelCoordinatesAndReadsCenteredHollowDimensions(int type, float secondRadius)
    {
        var model = Open(type, code: 20, radius: 20, secondRadius: secondRadius).ReadModel();
        var part = Assert.Single(model.Parts);
        var path = Assert.IsType<ModelPolybeamPath>(part.PolybeamPath);
        Assert.Equal([new(10, 20, 30), new(10, 20, 110), new(10, 40, 130), new(10, 120, 130)], path.Vertices);
        Assert.Equal(new ModelPolybeamArc(1, new(10, 40, 110), new(-1, 0, 0), 20, Math.PI / 2), path.Arc);
        Assert.Equal(new ModelRoundSection(28, 22), part.RoundSection);
        var sweep = Assert.IsType<ModelRoundPolybeamGeometry>(part.ResolveRoundPolybeamGeometry());
        Assert.Equal(new ModelRoundPolybeamGeometry(new(28, 22), path.Arc,
            new(10, 20, 110), new(10, 40, 130), new(10, 20, 30), new(10, 120, 130)), sweep);

        using var json = JsonDocument.Parse(model.ToJson());
        JsonElement value = json.RootElement.GetProperty("parts")[0].GetProperty("polybeamPath");
        Assert.Equal(120, value.GetProperty("vertices")[3].GetProperty("y").GetDouble());
        Assert.Equal(20, value.GetProperty("arc").GetProperty("radius").GetDouble());
    }

    [Fact]
    public void PreservesTheBuiltInHollowPolybeamWhenItsPrefixIsListedAsAnAlias()
    {
        var options = new TdbReadOptions { RoundBarProfileAliases = new HashSet<string> { "O" } };
        var part = Assert.Single(Open(2, code: 20, radius: 20, options: options).ReadModel().Parts);
        Assert.Equal(new ModelRoundSection(28, 22), part.RoundSection);
    }

    [Theory]
    [InlineData("D", "D", 2, 0, true)]
    [InlineData("RB", "RB", 2, 0, true)]
    [InlineData("RB", "rb", 2, 0, false)]
    [InlineData("RB", "RB", 2, 1, false)]
    [InlineData("RB", "RB", 11, 0, false)]
    public void ReadsSolidQuarterBendsWithAnExactProfilePrefix(string prefix, string alias, int type, int depth, bool supported)
    {
        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { alias };
        var opts = new TdbReadOptions { RoundBarProfileAliases = aliases };
        aliases.Add(prefix);
        var part = Assert.Single(Open(type, code: 20, radius: 20, depth: depth, prefix: prefix,
            sectionParameters: "28", options: opts).ReadModel().Parts);
        Assert.Equal(prefix + "28", part.Profile);
        Assert.NotNull(part.PolybeamPath);
        Assert.Equal(supported ? new ModelRoundSection(28, 0) : null, part.RoundSection);
        Assert.Equal(supported, part.ResolveRoundPolybeamGeometry().HasValue);
    }

    [Theory]
    [InlineData(2, 20, 0, 0, true)]
    [InlineData(2, 8, 0, 0, false)]
    [InlineData(2, 20, 1, 0, false)]
    [InlineData(2, 20, 0, 0.01, false)]
    [InlineData(11, 20, 0, 0, false)]
    public void ReadsCenteredRectangularBendsWithAConfirmedSectionFrame(
        int type, float radius, int depth, double originShift, bool supported)
    {
        var model = Open(type, code: 20, radius: radius, depth: depth,
            centerShift: originShift, rectangularBend: true).ReadModel();
        var part = Assert.Single(model.Parts);

        Assert.Equal(4, Assert.IsType<ModelPolybeamPath>(part.PolybeamPath).Vertices.Count);
        Assert.Equal(supported ? new ModelRectangularSection(40, 20) : null, part.RectangularSection);
        Assert.Null(part.PolybeamRectangularPlacement);
        using var json = JsonDocument.Parse(model.ToJson());
        var value = json.RootElement.GetProperty("parts")[0];
        Assert.Equal(supported, value.TryGetProperty("rectangularSection", out _));
    }

    [Fact]
    public void ReadsTheMajorArcThroughTheMiddlePoint()
    {
        var part = Assert.Single(Open(2, code: 40, radius: 0, farMiddle: true).ReadModel().Parts);
        var path = Assert.IsType<ModelPolybeamPath>(part.PolybeamPath);
        Assert.Equal([new(10, 20, 30), new(10, 120, 130)], path.Vertices);
        Assert.Equal(10, path.Arc.Center.X, 12);
        Assert.Equal(120, path.Arc.Center.Y, 12);
        Assert.Equal(30, path.Arc.Center.Z, 12);
        Assert.Equal(1, path.Arc.Normal.X, 12);
        Assert.Equal(0, path.Arc.Normal.Y, 12);
        Assert.Equal(0, path.Arc.Normal.Z, 12);
        Assert.Equal(3 * Math.PI / 2, path.Arc.SweepRadians, 12);
        Assert.Equal(100, path.Arc.Radius, 12);
        var sweep = Assert.IsType<ModelRoundPolybeamGeometry>(part.ResolveRoundPolybeamGeometry());
        Assert.Equal(path.Vertices[0], sweep.ArcStart);
        Assert.Equal(path.Vertices[1], sweep.ArcEnd);
        Assert.Null(sweep.LegStart);
        Assert.Null(sweep.LegEnd);
    }

    [Theory]
    [InlineData(0, 20, 0)]
    [InlineData(20, 120, 0)]
    [InlineData(20, 20, 1)]
    [InlineData(40, 1, 0)]
    public void LeavesUnresolvedPathsInStoredGeometry(int code, float radius, double anchorShift)
    {
        var part = Assert.Single(Open(2, code, radius, anchorShift).ReadModel().Parts);
        Assert.Null(part.PolybeamPath);
        Assert.Null(part.RoundSection);
        Assert.Equal(code, part.StoredGeometry!.Value.Points![1].Code);
    }

    [Theory]
    [InlineData(19, 0, 0)]
    [InlineData(20, 1, 0)]
    [InlineData(20, 0, 1)]
    public void LeavesUnconfirmedRoundingParametersInStoredGeometry(float secondRadius, float third, float fourth)
    {
        var part = Assert.Single(Open(2, code: 20, radius: 20, secondRadius: secondRadius,
            third: third, fourth: fourth).ReadModel().Parts);
        Assert.Null(part.PolybeamPath);
        Assert.Equal(new GeometryListPointParameters(20, secondRadius, third, fourth),
            part.StoredGeometry!.Value.Points![1].Parameters);
    }

    [Fact]
    public void KeepsThePathWithUnresolvedSectionPlacement()
    {
        var part = Assert.Single(Open(2, code: 20, radius: 20, depth: 1).ReadModel().Parts);
        Assert.NotNull(part.PolybeamPath);
        Assert.Null(part.RoundSection);
        Assert.Null(part.ResolveRoundPolybeamGeometry());
    }

    [Fact]
    public void RejectsASweepWhoseOutsideRadiusReachesTheBendCenter()
    {
        var part = Assert.Single(Open(2, code: 20, radius: 14).ReadModel().Parts);
        Assert.NotNull(part.PolybeamPath);
        Assert.Equal(new ModelRoundSection(28, 22), part.RoundSection);
        Assert.Null(part.ResolveRoundPolybeamGeometry());
    }

    [Theory]
    [InlineData(2, 0, -20, 0)]
    [InlineData(1, 1, 20, 10)]
    [InlineData(1, 2, 20, -10)]
    public void ReadsTheRectangularSectionOffsetsOnAHorizontalArc(int plane, int depth, double height, double radial)
    {
        var model = Open(2, code: 40, radius: 0, farMiddle: true, depth: depth, plane: plane).ReadModel();
        var part = Assert.Single(model.Parts);
        Assert.Equal(new ModelRectangularSection(40, 20), part.RectangularSection);
        Assert.Equal(new ModelPolybeamRectangularPlacement(height, radial), part.PolybeamRectangularPlacement);
        Assert.Null(part.RectangularSectionPlacement);
        using var json = JsonDocument.Parse(model.ToJson());
        JsonElement value = json.RootElement.GetProperty("parts")[0].GetProperty("polybeamRectangularPlacement");
        Assert.Equal(height, value.GetProperty("heightOffset").GetDouble());
        Assert.Equal(radial, value.GetProperty("radialOffset").GetDouble());
    }

    [Fact]
    public void KeepsTheArcWhenTheRectangularSectionFrameDisagreesWithPositioning()
    {
        var part = Assert.Single(Open(2, code: 40, radius: 0, farMiddle: true, plane: 1, centerShift: 1).ReadModel().Parts);
        Assert.NotNull(part.PolybeamPath);
        Assert.Null(part.RectangularSection);
        Assert.Null(part.PolybeamRectangularPlacement);
        Assert.Null(part.ResolveRectangularPolybeamGeometry());
    }

    [Fact]
    public void ResolvesBothCircularBoundariesAtAnObliqueFitting()
    {
        var part = Assert.Single(Open(2, code: 40, radius: 0, farMiddle: true, plane: 1, depth: 1).ReadModel().Parts);
        var origin = new ModelVector3D(120, 130, 10);
        var normal = new ModelVector3D(1, -2, 0);
        part.PlaneOperations = [Fitting(part, 1, origin, normal)];

        var stock = Assert.IsType<ModelRectangularPolybeamGeometry>(part.ResolveRectangularPolybeamGeometry(false));
        Assert.False(stock.HasEndFitting);
        Assert.Equal(120, stock.BottomCenter.X, 12);
        Assert.Equal(30, stock.BottomCenter.Y, 12);
        Assert.Equal(10, stock.BottomCenter.Z, 12);
        Assert.Equal(-1, stock.ReferenceRadial.X, 12);
        Assert.Equal(0, stock.ReferenceRadial.Y, 12);
        Assert.Equal(0, stock.ReferenceRadial.Z, 12);
        Assert.Equal(40, stock.Height);
        Assert.Equal(100, stock.InnerBoundary.Radius, 12);
        Assert.Equal(120, stock.OuterBoundary.Radius, 12);
        Assert.Equal(0, stock.InnerBoundary.StartAngleRadians);
        Assert.Equal(0, stock.OuterBoundary.StartAngleRadians);
        Assert.Equal(3 * Math.PI / 2, stock.InnerBoundary.EndAngleRadians, 12);
        Assert.Equal(stock.InnerBoundary.EndAngleRadians, stock.OuterBoundary.EndAngleRadians);

        var fitted = Assert.IsType<ModelRectangularPolybeamGeometry>(part.ResolveRectangularPolybeamGeometry());
        Assert.True(fitted.HasEndFitting);
        Assert.Equal(stock.InnerBoundary.EndAngleRadians, fitted.InnerBoundary.EndAngleRadians, 12);
        Assert.True(fitted.OuterBoundary.EndAngleRadians < stock.OuterBoundary.EndAngleRadians);
        foreach (var arc in new[] { fitted.InnerBoundary, fitted.OuterBoundary })
        {
            var (sin, cos) = Math.SinCos(arc.EndAngleRadians);
            double x = fitted.BottomCenter.X - arc.Radius * cos;
            double y = fitted.BottomCenter.Y - arc.Radius * sin;
            Assert.Equal(0, (x - origin.X) * normal.X + (y - origin.Y) * normal.Y, 10);
        }
    }

    [Fact]
    public void UsesStockBoundariesWhenTwoFittingsClaimTheSameEnd()
    {
        var part = Assert.Single(Open(2, code: 40, radius: 0, farMiddle: true, plane: 1, depth: 1).ReadModel().Parts);
        var origin = new ModelVector3D(120, 130, 10);
        part.PlaneOperations = [Fitting(part, 1, origin, new(1, -2, 0)), Fitting(part, 2, origin, new(1, -3, 0))];

        var stock = Assert.IsType<ModelRectangularPolybeamGeometry>(part.ResolveRectangularPolybeamGeometry(false));
        Assert.Equal(stock, part.ResolveRectangularPolybeamGeometry());
    }

    private static ModelPlaneOperation Fitting(ModelPart part, int id, ModelVector3D origin, ModelVector3D normal)
    {
        var operand = new ModelObject(id, Guid.Empty, 9, 0, 0, null, null);
        return new(new RelationRow(id, 9, part.Id, id, "", 0), part, operand,
            new CoordsysRow(id, id, origin.X, origin.Y, origin.Z, 100), default, normal);
    }

    private static Db1Document Open(int type, int code, float radius, double anchorShift = 0,
        bool farMiddle = false, int depth = 0, int plane = 0, double centerShift = 0, bool rectangularBend = false,
        float secondRadius = 0, float third = 0, float fourth = 0, string prefix = "O",
        string sectionParameters = "28-3", TdbReadOptions? options = null)
    {
        bool horizontal = plane != 0;
        double middleZ = farMiddle ? -70 : 130;
        double middleY = farMiddle ? 120 : 20;
        var list = new byte[456];
        Le32(725).CopyTo(list, 0);
        F64(middleY - 20).CopyTo(list, horizontal ? 24 : 104);
        F64(100).CopyTo(list, horizontal ? 32 : 112);
        F64(middleZ - 30).CopyTo(list, horizontal ? 104 : 184);
        F64(100).CopyTo(list, horizontal ? 112 : 192);
        BinaryPrimitives.WriteSingleLittleEndian(list.AsSpan(260), radius);
        BinaryPrimitives.WriteSingleLittleEndian(list.AsSpan(300), secondRadius);
        BinaryPrimitives.WriteSingleLittleEndian(list.AsSpan(380), third);
        BinaryPrimitives.WriteSingleLittleEndian(list.AsSpan(420), fourth);
        Le32(code).CopyTo(list, 340);
        Le32(int.MaxValue).CopyTo(list, 348);

        var attrs = new byte[372];
        Le32(33).CopyTo(attrs, 0);
        Le32(type).CopyTo(attrs, 4);
        Le32(horizontal ? 74 : 4).CopyTo(attrs, 8);
        if (!horizontal && !rectangularBend) Ascii(prefix).CopyTo(attrs, 116);
        Le32(51).CopyTo(attrs, 180);
        var pose = new byte[52];
        Le32(52).CopyTo(pose, 0);
        Le32(plane).CopyTo(pose, 28);
        Le32(depth).CopyTo(pose, 44);
        // Signed zeros are equivalent to positive zeros for numeric offsets.
        Le32(int.MinValue).CopyTo(pose, 48);

        byte[] data = Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Section(1, Concat(Le32(15), new byte[24], Le32(type), Le32(2), new byte[36])),
            Section(10, Concat(Le32(15), Le32(33), Le32(52), Le32(81), Le32(82), Le32(600),
                Le32(horizontal || rectangularBend ? 84 : 0), new byte[4],
                F64(rectangularBend ? 10 + centerShift : 0), F64(rectangularBend ? 20 : 0),
                F64(horizontal ? 10 + (plane == 1 ? 20 : -20) + centerShift : rectangularBend ? 30 : 0), new byte[8])),
            horizontal
                ? Section(13, Point(81, 20, 30, 10), Point(82, middleY, middleZ, 10 + anchorShift))
                : Section(13, Point(81, 10, 20, 30), Point(82, 10 + anchorShift, middleY, middleZ)),
            Section(36, list),
            Section(44, attrs),
            Section(47, rectangularBend
                ? Concat(F64(0), F64(0), F64(1), F64(1), F64(0), F64(0), Le32(84))
                : Concat(F64(1), F64(0), F64(0), F64(0), F64(0), F64(1), Le32(84))),
            Section(50, TextRow(51, 0, 0, Ascii(horizontal || rectangularBend ? "40*20" : sectionParameters))[1..46]),
            Section(119, pose),
            Section(127, Concat(Le32(600), Le32(0), Le32(3), Le32(0), Le32(725), Le32(0))));
        using var stream = new MemoryStream(Gzip(data));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream, options: options));
    }

    private static byte[] Section(int key, params byte[][] bodies) =>
        Db1Section(key, bodies[0].Length, [1], bodies.Select(body => ((byte)4, body, 1, 2)).ToArray());

    private static byte[] Point(int id, double x, double y, double z) =>
        Concat(Le32(id), Le32(0), F64(x), F64(y), F64(z));

    private static byte[] F64(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
