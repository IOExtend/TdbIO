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
