using Xunit;

namespace TdbIO.Tests;

public sealed class RebarLegSurfaceContourTests
{
    [Fact]
    public void AppliesFittingAndOverlappingCutsAndKeepsTheInteriorHole()
    {
        var part = Part();
        part.PlaneOperations =
        [
            new(new(1, 9, part.Id, 11, "", 0), part, part, new(11, 0, 5, 0, 0, 0),
                default, new(1, 0, 0)),
        ];
        part.GeometryOperations =
        [
            PlateCut(1, part, Plate(20, 40, -15, -5)),
            PlateCut(2, part, Plate(25, 50, -15, -5)),
            PlateCut(3, part, Plate(60, 70, -2, 2)),
            PlateCut(4, part, Plate(80, 90, -2, 2, lowerY: 10)),
        ];

        var contour = Assert.IsType<ModelRebarLegSurfaceContour>(Surface(part, 10).ResolvePlanarContour());
        Assert.Equal(new ModelVector3D(0, 1, 0), contour.Normal);
        AssertRing(contour.OuterBoundary,
            [(5, -10), (20, -10), (20, -5), (50, -5), (50, -10), (100, -10), (100, 10), (5, 10)]);
        AssertRing(Assert.Single(contour.Holes), [(60, -2), (60, 2), (70, 2), (70, -2)]);
        Assert.Null(Surface(part, 65).ResolvePlanarContour());
    }

    [Fact]
    public void JoinsCutoutsThatShareAnEdgeWithoutLeavingAnInteriorEdge()
    {
        var part = Part();
        part.GeometryOperations =
        [
            PlateCut(1, part, Plate(40, 50, -5, 5)),
            PlateCut(2, part, Plate(50, 60, -5, 5)),
        ];
        var contour = Assert.IsType<ModelRebarLegSurfaceContour>(Surface(part, 15).ResolvePlanarContour());
        AssertRing(Assert.Single(contour.Holes), [(40, -5), (60, -5), (60, 5), (40, 5)]);
    }

    [Fact]
    public void SelectsTheComponentContainingThePickWhenACutDividesTheFace()
    {
        var part = Part();
        part.GeometryOperations = [PlateCut(1, part, Plate(40, 60, -15, 15))];
        var left = Assert.IsType<ModelRebarLegSurfaceContour>(Surface(part, 15).ResolvePlanarContour());
        var right = Assert.IsType<ModelRebarLegSurfaceContour>(Surface(part, 75).ResolvePlanarContour());
        AssertRing(left.OuterBoundary, [(0, -10), (40, -10), (40, 10), (0, 10)]);
        AssertRing(right.OuterBoundary, [(60, -10), (100, -10), (100, 10), (60, 10)]);
        Assert.Empty(left.Holes);
        Assert.Empty(right.Holes);
        Assert.Null(Surface(part, 50).ResolvePlanarContour());
    }

    [Fact]
    public void TrimsACutterSectionBeforeRemovingItFromTheHostFace()
    {
        var part = Part();
        var cut = PlateCut(1, part, Plate(40, 60, -5, 5));
        cut.Operand.PlaneOperations =
        [
            new(new(2, 12, cut.Operand.Id, 12, "", 0), cut.Operand, cut.Operand,
                new(12, 0, 50, 0, 0, 0), default, new(1, 0, 0)),
        ];
        part.GeometryOperations = [cut];

        var contour = Assert.IsType<ModelRebarLegSurfaceContour>(Surface(part, 75).ResolvePlanarContour());
        AssertRing(Assert.Single(contour.Holes), [(40, -5), (50, -5), (50, 5), (40, 5)]);
    }

    [Fact]
    public void IntersectsTransverseCircularCutEdgesInModelCoordinates()
    {
        var part = Part();
        ModelVector3D[] Ring(double z) => [new(55, 8, z), new(50, 13, z), new(45, 8, z), new(50, 3, z)];
        ModelPlateArc[] arcs = Enumerable.Range(0, 4)
            .Select(i => new ModelPlateArc(i, new(50, 8, 7), 5, Math.PI / 2)).ToArray();
        part.GeometryOperations = [PlateCut(1, part, new(10, new(0, 0, 1), Ring(2), Ring(12), arcs))];

        var contour = Assert.IsType<ModelRebarLegSurfaceContour>(Surface(part, 75).ResolvePlanarContour());
        double reach = Math.Sqrt(21);
        AssertRing(contour.OuterBoundary, [(0, -10), (100, -10), (100, 10), (50 + reach, 10), (50 + reach, 2),
            (50 - reach, 2), (50 - reach, 10), (0, 10)]);
        Assert.Empty(contour.Holes);
    }

    [Fact]
    public void LeavesTheFaceUnresolvedWhenItCannotApplyAnOperation()
    {
        var part = Part();
        part.GeometryOperations = [new(new(1, 38, part.Id, 2, "", 0), Part())];
        Assert.Null(Surface(part, 15).ResolvePlanarContour());
    }

    private static ModelPart Part() =>
        new(1, Guid.Empty, 2, 0, 0, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, 0, 0, 0), new(2, 100, 0, 0), 100, null)
        {
            LocalFrame = new(default, new(1, new(1, 0, 0), new(0, 1, 0))),
            RectangularSection = new(20, 20),
            RectangularSectionPlacement = default(ModelRectangularSectionPlacement),
        };

    private static ModelRebarLegSurface Surface(ModelPart part, double x) =>
        new(default, 0, null, null)
        {
            ParentPart = part,
            StoredPick = new(new(x, 10, 0), new(0, 1, 0)),
        };

    private static ModelPartGeometryOperation PlateCut(int id, ModelPart part, ModelPlateGeometry geometry)
    {
        var operand = new ModelPart(id + 100, Guid.Empty, 11, 1, 0, null, null, "", "", "", "", 1, 0, 0, "",
            null, null, 0, null) { CenteredPlateGeometry = geometry };
        return new(new(id, 11, part.Id, operand.Id, "", 0), operand);
    }

    private static ModelPlateGeometry Plate(double left, double right, double bottom, double top, double lowerY = 5)
    {
        ModelVector3D[] Ring(double y) => [new(left, y, bottom), new(right, y, bottom), new(right, y, top), new(left, y, top)];
        return new(10, new(0, 1, 0), Ring(lowerY), Ring(lowerY + 10));
    }

    private static void AssertRing(IReadOnlyList<ModelVector3D> ring, (double X, double Z)[] expected)
    {
        Assert.Equal(expected.Length, ring.Count);
        foreach (var target in expected)
            Assert.Contains(ring, actual => Math.Abs(actual.X - target.X) < 1e-6 &&
                Math.Abs(actual.Y - 10) < 1e-6 && Math.Abs(actual.Z - target.Z) < 1e-6);
    }
}
