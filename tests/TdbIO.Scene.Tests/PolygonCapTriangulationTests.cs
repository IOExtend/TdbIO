using Clipper2Lib;
using IOScene;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed class PolygonCapTriangulationTests
{
    [Fact]
    public void ReferenceFaceKeepsTwoOpeningsAndUsesOnlySourceVertices()
    {
        Vector3d[] vertices =
        [
            new(0, 0, 0), new(9, 0, 0), new(10, 1, 0), new(10, 6, 0), new(0, 6, 0),
            new(1, 1, 0), new(4, 1, 0), new(4, 5, 0), new(1, 5, 0),
            new(6, 1, 0), new(8, 1, 0), new(9, 2, 0), new(9, 5, 0), new(6, 5, 0),
        ];
        (IEnumerable<int> Indices, int? Parent)[] rings =
        [
            ([0, 1, 2, 3, 4], null),
            ([5, 6, 7, 8], 0),
            ([9, 10, 11, 12, 13], 0),
        ];

        var triangles = TrimBimMeshTriangulation.TriangulateMesh(vertices, null, rings, out int faces, out int skipped);

        Assert.Equal(1, faces);
        Assert.Equal(0, skipped);
        Assert.Equal(Enumerable.Range(0, vertices.Length), triangles.Distinct().Order());

        double area = 0;
        foreach (var triangle in triangles.Chunk(3))
        {
            var a = vertices[triangle[0]];
            var b = vertices[triangle[1]];
            var c = vertices[triangle[2]];
            double twiceArea = Vector3d.Cross(b - a, c - a).Z;
            Assert.True(twiceArea > 0);
            var center = (a + b + c) / 3;
            Assert.False(center.X is > 1 and < 4 && center.Y is > 1 and < 5);
            Assert.False(center.X is > 6 and < 9 && center.Y is > 1 and < 5 && center.X - center.Y < 7);
            area += twiceArea / 2;
        }
        Assert.Equal(36, area);
    }


    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TriangulatesSeparateSurfacesWithoutJoiningTheirBoundaries(bool useDelaunay)
    {
        Path64 first = [new(0, 0), new(2_000_000, 1), new(4_000_000, 0), new(4_000_000, 1000), new(0, 1000)];
        Path64 second = [new(0, 1200), new(1000, 1200), new(1000, 2200), new(0, 2200)];
        Paths64 rings = [first, second];

        var triangles = Assert.IsType<int[]>(PolygonCapTriangulation.TriangulateCap(
            rings, PolygonCapTriangulation.TwiceArea(rings), useDelaunay));
        Assert.Equal(15, triangles.Length);
        for (int i = 0; i < triangles.Length; i += 3)
        {
            bool firstRing = triangles[i] < first.Count;
            Assert.Equal(firstRing, triangles[i + 1] < first.Count);
            Assert.Equal(firstRing, triangles[i + 2] < first.Count);
        }
    }

    [Theory]
    [InlineData(2, 2, 4, 4)]
    [InlineData(3, 3, 7, 7)]
    public void RejectsOuterRingsWithOverlappingInteriors(int x0, int y0, int x1, int y1)
    {
        Paths64 rings =
        [
            [new(0, 0), new(6, 0), new(6, 6), new(0, 6)],
            [new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1)],
        ];

        Assert.Null(PolygonCapTriangulation.TriangulateCap(rings, PolygonCapTriangulation.TwiceArea(rings)));
    }

    [Fact]
    public void ReferenceFaceCancelsARetracedEdge()
    {
        Vector3d[] vertices = [new(0, 0, 0), new(4, 0, 0), new(2, 0, 0), new(2, 2, 0), new(0, 2, 0)];
        var triangles = TrimBimMeshTriangulation.TriangulateMesh(vertices, null, [(Enumerable.Range(0, 5), null)],
            out int faces, out int skipped);

        Assert.Equal(1, faces);
        Assert.Equal(0, skipped);
        Assert.Equal(new[] { 0, 2, 3, 4 }, triangles.Distinct().Order());
        Assert.Equal(4, triangles.Chunk(3).Sum(t => TriangleArea(vertices, t)));
    }

    [Fact]
    public void ReferenceFaceSplitsAtAStoredVertexOnAnotherEdge()
    {
        Vector3d[] vertices =
        [
            new(1, 2, 0), new(2, 1, 0), new(2, 0, 0), new(0, 0, 0),
            new(0, 4, 0), new(1, 4, 0), new(0, 2, 0),
        ];
        var triangles = TrimBimMeshTriangulation.TriangulateMesh(vertices, null, [(Enumerable.Range(0, 7).Reverse(), null)],
            out int faces, out int skipped);

        Assert.Equal(1, faces);
        Assert.Equal(0, skipped);
        Assert.Equal(12, triangles.Count);
        Assert.Equal(4.5, triangles.Chunk(3).Sum(t => TriangleArea(vertices, t)));
        var upper = Assert.Single(triangles.Chunk(3), t => t.Contains(4));
        Assert.Equal(new[] { 4, 5, 6 }, upper.Order());
    }

    [Fact]
    public void ReferenceFaceKeepsAHoleConnectedByARetracedEdge()
    {
        Vector3d[] vertices =
        [
            new(0, 0, 0), new(6, 0, 0), new(6, 6, 0), new(0, 6, 0),
            new(2, 2, 0), new(2, 4, 0), new(4, 4, 0), new(4, 2, 0),
        ];
        int[] boundary = [0, 1, 2, 3, 0, 4, 5, 6, 7, 4];
        var triangles = TrimBimMeshTriangulation.TriangulateMesh(vertices, null, [(boundary, null)],
            out int faces, out int skipped);

        Assert.Equal(1, faces);
        Assert.Equal(0, skipped);
        Assert.Equal(32, triangles.Chunk(3).Sum(t => TriangleArea(vertices, t)));
        Assert.Equal(Enumerable.Range(0, 8), triangles.Distinct().Order());
    }

    [Fact]
    public void ReferenceFaceRejectsACrossingThatRequiresANewVertex()
    {
        Vector3d[] vertices = [new(0, 0, 0), new(4, 4, 0), new(0, 3, 0), new(2, 0, 0)];
        var triangles = TrimBimMeshTriangulation.TriangulateMesh(vertices, null, [(Enumerable.Range(0, 4), null)],
            out int faces, out int skipped);

        Assert.Equal(1, faces);
        Assert.Equal(1, skipped);
        Assert.Empty(triangles);
    }

    private static double TriangleArea(Vector3d[] vertices, int[] triangle)
    {
        var a = vertices[triangle[0]];
        var b = vertices[triangle[1]];
        var c = vertices[triangle[2]];
        double area = Vector3d.Cross(b - a, c - a).Z * 0.5;
        Assert.True(area > 0);
        return area;
    }
}
