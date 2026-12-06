using Clipper2Lib;
using IOScene;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed partial class TdbSceneReaderTests
{
    [Fact]
    public void OpensABoltPassageCenteredOnASnappedFaceSeam()
    {
        const double seam = 2e-9;
        const double corners = 8e-9;
        var (mesh, rim) = TestWeb(seam, corners, seam, corners);
        double original = ClosedVolume(mesh, -Vector3d.UnitZ);
        var cut = ConvexPrismCuts.ApplyBoltHoles(mesh, [(1, rim)], section: null);
        double removed = original - ClosedVolume(cut, -Vector3d.UnitZ);
        double expected = 12 * 0.009 * 0.009 * Math.Sin(Math.Tau / 24) * 0.01;
        Assert.InRange(removed, expected - 1e-10, expected + 1e-10);
    }

    [Theory]
    [InlineData(-0.002, true)]
    [InlineData(-0.0001, false)]
    public void OpensAShortenedPassageWhenItsEntireRimStaysInsideTheConfirmedSpan(double capHeight, bool fits)
    {
        const double capSlope = 0.02;
        const double halfSide = 0.05;
        double offset = capSlope * halfSide;
        var (mesh, rim) = TestWeb(capHeight - offset, capHeight + offset, capHeight + offset, capHeight - offset);
        double original = ClosedVolume(mesh, -Vector3d.UnitZ);
        var cut = ConvexPrismCuts.ApplyBoltHoles(mesh, [(1, rim)], section: null);
        double removed = original - ClosedVolume(cut, -Vector3d.UnitZ);
        double expected = fits ? 12 * 0.009 * 0.009 * Math.Sin(Math.Tau / 24) * (0.01 + capHeight) : 0;
        Assert.InRange(removed, expected - 1e-10, expected + 1e-10);
    }

    [Fact]
    public void JoinsOverlappingSlotsAndARoundOpeningAcrossTheSameFaces()
    {
        var (mesh, round) = TestWeb(0, 0, 0, 0);
        double original = ClosedVolume(mesh, -Vector3d.UnitZ);
        var first = new ModelBoltSlotRim(round.Passage, round.RadiusX, round.RadiusY, new(6, 0, 0));
        var second = first with { Passage = round.Passage with { First = new(6, 0, 0), Second = new(6, 0, -10) } };
        var cut = ConvexPrismCuts.ApplyBoltHoles(mesh, [(1, round)], section: null, slots: [first, second]);

        const double radius = 0.009;
        double expected = (12 * radius * radius * Math.Sin(Math.Tau / 24) + 2 * radius * 0.018) * 0.01;
        Assert.InRange(original - ClosedVolume(cut, -Vector3d.UnitZ), expected - 1e-10, expected + 1e-10);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CutsTheWebDepthWithoutRemovingTheSurroundingFillet(bool slotted)
    {
        var part = Assert.Single(SinglePartModel("SECTION", null, null).Parts);
        var member = new ModelISectionMemberGeometry(new(200, 100, 6, 10, 10), default, new(200, 0, 0),
            new(1, 0, 0), new(0, 0, 1), new(0, 1, 0));
        var mesh = Assert.IsType<SceneGeometry>(CatalogISectionMesh.Create(1, member));
        double stock = ClosedVolume(mesh, Vector3d.UnitX);
        var passage = new ModelBoltPassage(0, part, new(75, -3, 90.25), new(75, 3, 90.25),
            ModelBoltPassageSource.ISectionWebFillet);
        var round = new ModelBoltRoundHoleRim(passage, new(3, 0, 0), new(0, 0, 3));
        var cut = slotted
            ? ConvexPrismCuts.ApplyBoltHoles(mesh, [], member, [new(passage, round.RadiusX, round.RadiusY, new(4, 0, 0))])
            : ConvexPrismCuts.ApplyBoltHoles(mesh, [(1, round)], member);
        const double radius = 0.003;
        double area = 12 * radius * radius * Math.Sin(Math.Tau / 24);
        if (slotted) area += 2 * radius * 0.008;
        double expected = area * 0.006;
        Assert.InRange(stock - ClosedVolume(cut, Vector3d.UnitX), expected - 1e-10, expected + 1e-10);
    }

    [Fact]
    public void OpensOpposingFullWidthSlotsAtTangentRootFillets()
    {
        const double inner = 69.85, halfWidth = 77.7875;
        const double radius = 10.31874942779541, halfExtension = 2.3812499046325684;
        var part = Assert.Single(SinglePartModel("SECTION", null, null).Parts);
        var member = new ModelISectionMemberGeometry(new(161.925, 155.575, 7.9375, 11.1125, 12.7),
            new(0, 0, 0), new(0, 0, 300), new(0, 0, 1), new(1, 0, 0), new(0, -1, 0));
        var stock = Assert.IsType<SceneGeometry>(CatalogISectionMesh.Create(1, member));
        var slots = new List<ModelBoltSlotRim>();
        foreach (double side in new[] { -1d, 1d })
        foreach (double station in new[] { 175d, 251.2 })
        {
            var passage = new ModelBoltPassage(slots.Count, part, new(side * inner, -side * halfWidth, station),
                new(side * inner, side * halfWidth, station), ModelBoltPassageSource.ISectionFlangeWidth);
            slots.Add(new(passage, new(side * radius, 0, 0), new(0, 0, radius), new(side * halfExtension, 0, 0)));
        }

        var cut = ConvexPrismCuts.ApplyBoltHoles(stock, [], member, slots);
        Assert.True(ClosedVolume(cut) < ClosedVolume(stock));
        foreach (var slot in slots)
        {
            var position = slot.Passage.First;
            double x = (position.X + Math.CopySign(5, position.X)) * 0.001;
            double z = (position.Z + 0.5) * 0.001;
            Assert.True(CrossesWidth(stock, x, z));
            Assert.False(CrossesWidth(cut, x, z));
            Assert.True(CrossesWidth(cut, x, z - 0.025));
        }

        static bool CrossesWidth(SceneGeometry mesh, double x, double z)
        {
            for (int i = 0; i < mesh.Indices.Count; i += 3)
            {
                var a = mesh.Vertices[mesh.Indices[i]];
                var b = mesh.Vertices[mesh.Indices[i + 1]];
                var c = mesh.Vertices[mesh.Indices[i + 2]];
                double ab = Side(a, b, x, z), bc = Side(b, c, x, z), ca = Side(c, a, x, z);
                if ((ab >= 0 && bc >= 0 && ca >= 0 || ab <= 0 && bc <= 0 && ca <= 0) &&
                    Side(a, b, c.X, c.Z) != 0)
                    return true;
            }
            return false;

            static double Side(Vector3d a, Vector3d b, double x, double z) =>
                (b.X - a.X) * (z - a.Z) - (b.Z - a.Z) * (x - a.X);
        }
    }

    [Theory]
    [InlineData(85, false, true, 0)]
    [InlineData(85, true, true, 0)]
    [InlineData(3, false, false, 0)]
    [InlineData(90, false, true, 2)]
    [InlineData(90, true, false, 2)]
    public void CutsOnlyTheSavedDepthWhenTwoSlotsCrossTheInsideCrease(double station, bool reverse, bool cuts,
        double extraDepth)
    {
        var part = Assert.Single(SinglePartModel("BPL10X100", null, null).Parts);
        var plate = Assert.IsType<ModelBentPlateGeometry>(Internal.BentPlateReader.Read(
            default(ObjectRow) with { Type = 2, Subtype = 2 },
            default(PartAttrRow) with { ObjType = 2, FormType = 4, Profile = "BPL" },
            "10X100", new(new(0, 0, 5), new(1, new(1, 0, 0), new(0, -1, 0))),
            new(new(1, 3, 1), [new(default, 0), new(new(100, 0, 0), 0), new(new(100, 0, 60), 0)]),
            default(PositioningRow) with { DepthCode = 2 }, new(1, 0, 0, 0), new(2, 100, 0, 0)).Geometry);
        var mesh = Assert.IsType<SceneGeometry>(ExtrusionMesh.Create(1,
            plate.PositiveSide.Select(Metres).ToArray(), plate.NegativeSide.Select(Metres).ToArray(), -Vector3d.UnitY));
        double original = ClosedVolume(mesh, -Vector3d.UnitZ);

        var slots = new[] { -25, 25 }.Select((y, i) =>
        {
            ModelVector3D outside = new(station, y, 0);
            ModelVector3D inside = new(station, y, 10);
            var passage = new ModelBoltPassage(i, part, reverse ? inside : outside, reverse ? outside : inside,
                extraDepth > 0 ? ModelBoltPassageSource.BentPlateCrease : ModelBoltPassageSource.BaseGeometry);
            return extraDepth == 0 ? new ModelBoltSlotRim(passage, new(3, 0, 0), new(0, 3, 0), new(4, 0, 0)) :
                new(passage, new(0, 3, 0), new(3, 0, 0), new(0, 4, 0))
                {
                    ExtendedCutEnd = (reverse ? outside : inside) with { Z = reverse ? -extraDepth : 10 + extraDepth },
                };
        }).ToArray();
        var cut = ConvexPrismCuts.ApplyBoltHoles(mesh, [], section: null, slots, plate);

        const double radius = 0.003;
        double slotArea = 12 * radius * radius * Math.Sin(Math.Tau / 24) + 2 * radius * 0.008;
        double removed = original - ClosedVolume(cut, -Vector3d.UnitZ);
        // Beyond the nominal depth, the second leg occupies exactly half the slot at x = 90 mm.
        double expected = cuts ? 2 * slotArea * (0.01 + extraDepth * 0.001 / 2) : 0;
        Assert.InRange(removed, expected - 1e-10, expected + 1e-10);

        static Vector3d Metres(ModelVector3D point) => new(point.X * 0.001, point.Y * 0.001, point.Z * 0.001);
    }

    [Fact]
    public void KeepsAShortCapEdgeThatCollapsesOnTheInitialGrid()
    {
        Vector3d[] points =
        [
            new(0, 0, 0), new(0.001, 0, 0), new(0.001, 0.001, 0),
            new(2e-9, 0.001, 0), new(0, 0.001 - 2e-9, 0),
        ];
        List<Vector3d> vertices = [];
        List<Vector3d> normals = [];
        List<int> indices = [];
        Assert.True(PlaneCutCap.AppendOpeningPatch(points, Vector3d.UnitZ,
            [(1, 0), (2, 1), (3, 2), (4, 3), (0, 4)], vertices, normals, indices, tessellate: true));
        Assert.Equal(3 * (points.Length - 2), indices.Count);
        Assert.True(vertices.ToHashSet().SetEquals(points));
    }

    private static (SceneGeometry Mesh, ModelBoltRoundHoleRim Rim) TestWeb(double a, double b, double c, double d)
    {
        const double halfSide = 0.05;
        const double depth = 0.01;
        Vector3d[] vertices =
        [
            new(-halfSide, -halfSide, a), new(halfSide, -halfSide, b),
            new(halfSide, halfSide, c), new(-halfSide, halfSide, d),
            new(-halfSide, -halfSide, -depth), new(halfSide, -halfSide, -depth),
            new(halfSide, halfSide, -depth), new(-halfSide, halfSide, -depth),
        ];
        var mesh = new SceneGeometry
        {
            Topology = SceneTopology.Triangles,
            Vertices = vertices,
            Normals = vertices.Select(vertex => (vertex + Vector3d.UnitZ * (depth / 2)).Normalized()).ToArray(),
            Indices = [0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6,
                0, 4, 5, 0, 5, 1, 1, 5, 6, 1, 6, 2, 2, 6, 7, 2, 7, 3, 3, 7, 4, 3, 4, 0],
        };
        var part = Assert.Single(SinglePartModel("100*10", null, null).Parts);
        var passage = new ModelBoltPassage(0, part, new(0, 0, 0), new(0, 0, -10), ModelBoltPassageSource.BaseGeometry);
        var rim = new ModelBoltRoundHoleRim(passage, new(9, 0, 0), new(0, 9, 0));
        return (mesh, rim);
    }

    [Fact]
    public void RestoresNestedSubdivisionsFromCollinearCapTriangles()
    {
        Point64 a = new(0, 0), b = new(1, 0), c = new(3, 0), d = new(4, 0), e = new(0, 3);
        var result = new HashSet<(Point64, Point64, Point64)>();
        Assert.True(PolygonCapTriangulation.AppendTessellatedTriangles(
            [(a, d, e), (a, b, d), (d, c, b)], (p, q, r) => result.Add((p, q, r))));
        Assert.True(result.SetEquals([(a, b, e), (b, c, e), (c, d, e)]));
    }
}
