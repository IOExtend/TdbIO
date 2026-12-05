using Clipper2Lib;
using IOScene;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed partial class TdbSceneReaderTests
{
    [Fact]
    public void OpensABoltPassageCenteredOnASnappedFaceSeam()
    {
        const double halfSide = 0.05;
        const double depth = 0.01;
        const double seam = 2e-9;
        const double corners = 8e-9;
        Vector3d[] vertices =
        [
            new(-halfSide, -halfSide, seam), new(halfSide, -halfSide, corners),
            new(halfSide, halfSide, seam), new(-halfSide, halfSide, corners),
            new(-halfSide, -halfSide, -depth), new(halfSide, -halfSide, -depth),
            new(halfSide, halfSide, -depth), new(-halfSide, halfSide, -depth),
        ];
        var mesh = new SceneGeometry
        {
            Topology = SceneTopology.Triangles,
            Vertices = vertices,
            Normals = vertices.Select(vertex => new Vector3d(vertex.X, vertex.Y, vertex.Z).Normalized()).ToArray(),
            Indices = [0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6,
                0, 4, 5, 0, 5, 1, 1, 5, 6, 1, 6, 2, 2, 6, 7, 2, 7, 3, 3, 7, 4, 3, 4, 0],
        };
        var part = Assert.Single(SinglePartModel("100*10", null, null).Parts);
        var passage = new ModelBoltPassage(0, part, new(0, 0, 0), new(0, 0, -10), ModelBoltPassageSource.BaseGeometry);
        var rim = new ModelBoltRoundHoleRim(passage, new(9, 0, 0), new(0, 9, 0));
        double original = ClosedVolume(mesh, -Vector3d.UnitZ);
        var cut = ConvexPrismCuts.ApplyBoltHoles(mesh, [(1, rim)], section: null);
        double removed = original - ClosedVolume(cut, -Vector3d.UnitZ);
        double expected = 12 * 0.009 * 0.009 * Math.Sin(Math.Tau / 24) * depth;
        Assert.InRange(removed, expected - 1e-10, expected + 1e-10);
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
