using Clipper2Lib;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed class PolygonCapTriangulationTests
{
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
}
