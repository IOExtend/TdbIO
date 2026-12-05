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

    [Theory]
    [InlineData(false, 110.0)]
    [InlineData(true, 90.0)]
    public void ResolvesTheOrderedChordFacesOfEitherCurvedSide(bool inner, double radius)
    {
        var part = CurvedPart();
        var surface = CurvedSurface(part, inner);
        var faces = surface.ResolveContours();
        Assert.Equal(4, faces.Count);
        Assert.Null(surface.ResolvePlanarContour());
        for (int i = 0; i < faces.Count; i++)
        {
            var face = faces[i];
            double start = i * Math.PI / 8;
            double end = (i + 1) * Math.PI / 8;
            Assert.Equal(4, face.OuterBoundary.Count);
            Assert.Empty(face.Holes);
            CheckVertex(face, start, 0);
            CheckVertex(face, end, 0);
            CheckVertex(face, start, 20);
            CheckVertex(face, end, 20);
            double normalAngle = (i + 0.5) * Math.PI / 8;
            Assert.Equal((inner ? -1 : 1) * Math.Cos(normalAngle), face.Normal.X, 10);
            Assert.Equal((inner ? -1 : 1) * Math.Sin(normalAngle), face.Normal.Y, 10);
        }

        void CheckVertex(ModelRebarLegSurfaceContour face, double angle, double z) =>
            Assert.Contains(face.OuterBoundary, p => Math.Abs(p.X - radius * Math.Cos(angle)) < 1e-6 &&
                Math.Abs(p.Y - radius * Math.Sin(angle)) < 1e-6 && Math.Abs(p.Z - z) < 1e-6);
    }

    [Fact]
    public void AppliesTheCutToAllFacetsAndRequiresThePickToSurvive()
    {
        var part = CurvedPart();
        ModelVector3D[] Ring(double z) => [new(-30, -30, z), new(130, -30, z), new(130, 130, z), new(-30, 130, z)];
        part.GeometryOperations = [PlateCut(1, part, new(13, new(0, 0, 1), Ring(12), Ring(25)))];

        var faces = CurvedSurface(part, inner: false).ResolveContours();
        Assert.Equal(4, faces.Count);
        Assert.All(faces, face =>
        {
            Assert.Equal(4, face.OuterBoundary.Count);
            Assert.Equal(12, face.OuterBoundary.Max(p => p.Z), 8);
        });
        Assert.Empty(CurvedSurface(part, inner: false, z: 16).ResolveContours());
    }

    [Fact]
    public void LeavesTheArcUnresolvedWhenThePickDoesNotIdentifyAChord()
    {
        var part = CurvedPart();
        var surface = CurvedSurface(part, inner: false);
        var pick = surface.StoredPick!.Value;
        surface.StoredPick = pick with { Point = pick.Point with { X = pick.Point.X + 0.1 } };
        Assert.Empty(surface.ResolveContours());
    }

    [Fact]
    public void LeavesTheCurvedSideUnresolvedIfAFittingShortensIt()
    {
        var part = CurvedPart();
        var normal = new ModelVector3D(1, -0.2, 0).Unit()!.Value;
        part.PlaneOperations =
        [
            new(new(10, 9, part.Id, 11, "", 0), part, part, new(11, 0, 0, 100, 0, 0), default, normal),
        ];
        var fitted = Assert.IsType<ModelRectangularPolybeamGeometry>(part.ResolveRectangularPolybeamGeometry());
        Assert.True(fitted.HasEndFitting);
        Assert.True(fitted.OuterBoundary.EndAngleRadians < Math.PI / 2);
        Assert.Empty(CurvedSurface(part, inner: false).ResolveContours());
        Assert.Equal(4, CurvedSurface(part, inner: true).ResolveContours().Count);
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

    private static ModelPart CurvedPart() =>
        new(1, Guid.Empty, 2, 2, 0, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, 100, 0, 0), new(2, 0, 100, 0), 100 * Math.PI / 2, null)
        {
            LocalFrame = new(default, new(1, new(1, 0, 0), new(0, 1, 0))),
            RectangularSection = new(20, 20),
            PolybeamRectangularPlacement = new(10, 0),
            PolybeamPath = new([new(100, 0, 0), new(0, 100, 0)], new(0, default, new(0, 0, 1), 100, Math.PI / 2)),
        };

    private static ModelRebarLegSurface CurvedSurface(ModelPart part, bool inner, double z = 8)
    {
        const double middle = 3 * Math.PI / 16;
        double apothem = (inner ? 90 : 110) * Math.Cos(Math.PI / 16);
        var normal = new ModelVector3D(Math.Cos(middle), Math.Sin(middle), 0);
        return new(default, 0, null, null)
        {
            ParentPart = part,
            StoredPick = new(new(apothem * normal.X, apothem * normal.Y, z),
                inner ? new(-normal.X, -normal.Y, 0) : normal),
        };
    }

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
