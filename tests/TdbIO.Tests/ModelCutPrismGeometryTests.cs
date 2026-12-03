using Xunit;

namespace TdbIO.Tests;

public sealed class ModelCutPrismGeometryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolvesOutwardPlanesRegardlessOfStoredContourWinding(bool reverse)
    {
        ModelVector3D[] outline = [new(10, -2, 3), new(30, -2, 3), new(30, -2, 9), new(10, -2, 9)];
        if (reverse) Array.Reverse(outline);
        var prism = Assert.IsType<ModelCutPrismGeometry>(Plate(outline).ResolveConvexPrismGeometry());

        Assert.Equal(4, prism.SidePlanes.Count);
        Assert.Equal(new ModelCutBoundaryPlane(outline[0], new(0, -1, 0)), prism.StartPlane);
        Assert.Equal(new ModelCutBoundaryPlane(outline[0] with { Y = 8 }, new(0, 1, 0)), prism.EndPlane);
        Assert.All(prism.SidePlanes, plane => Assert.True(Distance(plane, new(20, 3, 6)) < 0));
        Assert.All(outline, vertex => Assert.All(prism.SidePlanes, plane => Assert.True(Distance(plane, vertex) <= 0)));
        Assert.All(new ModelVector3D[] { new(9, 3, 6), new(31, 3, 6), new(20, 3, 2), new(20, 3, 10) },
            outside => Assert.Single(prism.SidePlanes, plane => Distance(plane, outside) > 0));
    }

    [Fact]
    public void RejectsConcaveAndRoundedContours()
    {
        Assert.Null(Plate([new(0, -2, 0), new(20, -2, 0), new(10, -2, 4), new(20, -2, 10),
            new(0, -2, 10)]).ResolveConvexPrismGeometry());
        Assert.Null(Plate([new(0, -2, 0), new(20, -2, 0), new(20, -2, 10), new(0, -2, 10)],
            [new(0, new(0, 3, 5), 5, Math.PI / 2)]).ResolveConvexPrismGeometry());
    }

    [Fact]
    public void ResolvesTheFiniteDepthOfTheRectangularCut()
    {
        var operand = new ModelPart(15, Guid.Empty, 11, 0, 1, null, null, "", "PL", "", "", 1, 0, 0, "",
            new(1, 1, 2, 3), new(2, 11, 2, 3), 0, null)
        {
            RectangularSection = new(40, 20),
            RectangularSectionPlacement = new(0, 0, 0, 0),
            LocalFrame = new(new(1, 2, 3), new(1, new(1, 0, 0), new(0, 1, 0))),
        };
        var op = new ModelPartGeometryOperation(new(1, 11, 14, operand.Id, "", 0), operand);
        var prism = Assert.IsType<ModelCutPrismGeometry>(op.ResolveFiniteCutPrismGeometry());

        Assert.Equal(new ModelCutBoundaryPlane(new(1, 2, 3), new(-1, 0, 0)), prism.StartPlane);
        Assert.Equal(new ModelCutBoundaryPlane(new(11, 2, 3), new(1, 0, 0)), prism.EndPlane);
        Assert.All(prism.SidePlanes, plane => Assert.True(Distance(plane, new(5, 2, 3)) < 0));
        Assert.Contains(prism.SidePlanes, plane => Distance(plane, new(5, 23, 3)) > 0);
        Assert.Contains(prism.SidePlanes, plane => Distance(plane, new(5, 2, 14)) > 0);
        Assert.Null((op with { Relation = op.Relation with { Type = 38 } }).ResolveFiniteCutPrismGeometry());
    }

    private static ModelPlateGeometry Plate(ModelVector3D[] outline, ModelPlateArc[]? arcs = null) =>
        new(10, new(0, 1, 0), outline, outline.Select(p => p with { Y = 8 }).ToArray(), arcs);

    private static double Distance(ModelCutBoundaryPlane plane, ModelVector3D point) =>
        (point.X - plane.Origin.X) * plane.Normal.X + (point.Y - plane.Origin.Y) * plane.Normal.Y +
        (point.Z - plane.Origin.Z) * plane.Normal.Z;
}
