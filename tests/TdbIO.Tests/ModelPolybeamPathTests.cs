using System.Buffers.Binary;
using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ModelPolybeamPathTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(11)]
    public void RoundsTheCornerInModelCoordinatesAndReadsCenteredHollowDimensions(int type)
    {
        var model = Open(type, code: 20, radius: 20).ReadModel();
        var part = Assert.Single(model.Parts);
        var path = Assert.IsType<ModelPolybeamPath>(part.PolybeamPath);
        Assert.Equal([new(10, 20, 30), new(10, 20, 110), new(10, 40, 130), new(10, 120, 130)], path.Vertices);
        Assert.Equal(new ModelPolybeamArc(1, new(10, 40, 110), new(-1, 0, 0), 20, Math.PI / 2), path.Arc);
        Assert.Equal(new ModelRoundSection(28, 22), part.RoundSection);

        using var json = JsonDocument.Parse(model.ToJson());
        JsonElement value = json.RootElement.GetProperty("parts")[0].GetProperty("polybeamPath");
        Assert.Equal(120, value.GetProperty("vertices")[3].GetProperty("y").GetDouble());
        Assert.Equal(20, value.GetProperty("arc").GetProperty("radius").GetDouble());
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

    [Fact]
    public void KeepsThePathWithUnresolvedSectionPlacement()
    {
        var part = Assert.Single(Open(2, code: 20, radius: 20, depth: 1).ReadModel().Parts);
        Assert.NotNull(part.PolybeamPath);
        Assert.Null(part.RoundSection);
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
    }

    private static Db1Document Open(int type, int code, float radius, double anchorShift = 0,
        bool farMiddle = false, int depth = 0, int plane = 0, double centerShift = 0)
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
        Le32(BitConverter.SingleToInt32Bits(radius)).CopyTo(list, 260);
        Le32(code).CopyTo(list, 340);
        Le32(int.MaxValue).CopyTo(list, 348);

        var attrs = new byte[372];
        Le32(33).CopyTo(attrs, 0);
        Le32(type).CopyTo(attrs, 4);
        Le32(horizontal ? 74 : 4).CopyTo(attrs, 8);
        if (!horizontal) Ascii("O").CopyTo(attrs, 116);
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
                Le32(horizontal ? 84 : 0), new byte[20], F64(horizontal ? 10 + (plane == 1 ? 20 : -20) + centerShift : 0),
                new byte[8])),
            horizontal
                ? Section(13, Point(81, 20, 30, 10), Point(82, middleY, middleZ, 10 + anchorShift))
                : Section(13, Point(81, 10, 20, 30), Point(82, 10 + anchorShift, middleY, middleZ)),
            Section(36, list),
            Section(44, attrs),
            Section(47, Concat(F64(1), F64(0), F64(0), F64(0), F64(0), F64(1), Le32(84))),
            Section(50, TextRow(51, 0, 0, Ascii(horizontal ? "40*20" : "28-3"))[1..46]),
            Section(119, pose),
            Section(127, Concat(Le32(600), Le32(0), Le32(3), Le32(0), Le32(725), Le32(0))));
        using var stream = new MemoryStream(Gzip(data));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    private static byte[] Section(int key, params byte[][] bodies) =>
        Db1Section(key, bodies[0].Length, [1], bodies.Select(body => ((byte)4, body, 1, 2)).ToArray());

    private static byte[] Point(int id, double x, double y, double z) =>
        Concat(Le32(id), Le32(0), F64(x), F64(y), F64(z));

    private static byte[] F64(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
