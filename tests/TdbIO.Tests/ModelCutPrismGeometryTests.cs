using TdbIO.Internal;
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

    [Theory]
    [InlineData(0, "18.5", 18.5)]
    [InlineData(10, "18.5", null)]
    [InlineData(0, "0", null)]
    [InlineData(0, "NaN", null)]
    public void ReadsTheDiameterOfAFormZeroRoundCut(int form, string parameters, double? diameter)
    {
        var part = default(ObjectRow) with { Type = 11 };
        var attributes = default(PartAttrRow) with { ObjType = 11, FormType = form, Profile = "D" };
        var section = ParametricSectionReader.ReadRound(part, attributes, parameters);
        Assert.Equal(diameter, section?.OuterDiameter);
        if (section is { } round) Assert.Equal(0, round.InnerDiameter);
    }

    [Theory]
    [InlineData(true, 0, 0, true)]
    [InlineData(true, 0.0005, 0, true)]
    [InlineData(true, 0.002, 0, false)]
    [InlineData(true, 0, 0.002, false)]
    [InlineData(false, 0, 0, false)]
    public void ResolvesRoundCutOnlyWhenItsPlacementMatchesTheSavedFrame(bool centered, double endDrift,
        double originDrift, bool supported)
    {
        var operand = new ModelPart(15, Guid.Empty, 11, 0, 1, null, null, "", "D18.5", "", "", 1, 0, 0, "",
            new(1, 1, 2, 3), new(2, 11, 2 + endDrift, 3), 10, null)
        {
            RoundSection = new(18.5, 0),
            LocalFrame = new(new(1, 2 + originDrift, 3), new(1, new(1, 0, 0), new(0, 1, 0))),
            HasDefaultPositioning = centered,
        };
        var op = new ModelPartGeometryOperation(new(1, 11, 14, operand.Id, "", 0), operand);

        var tool = op.ResolveRoundCutGeometry();
        if (!supported)
        {
            Assert.Null(tool);
            return;
        }

        var round = Assert.IsType<ModelRoundMemberGeometry>(tool);
        Assert.Equal(new ModelRoundSection(18.5, 0), round.Section);
        Assert.Equal(new ModelVector3D(1, 2, 3), round.StartCenter);
        Assert.Equal(new ModelVector3D(11, 2, 3), round.EndCenter);
        Assert.Null((op with { Relation = op.Relation with { Type = 38 } }).ResolveRoundCutGeometry());
    }

    [Fact]
    public void ResolvesTheFilledOuterSweepOfAHollowRoundCuttingTool()
    {
        var operand = new ModelPart(15, Guid.Empty, 11, 2, 1, null, null, "", "O60-3", "", "", 1, 0, 0, "",
            null, null, 0, null)
        {
            RoundSection = new(60, 54),
            PolybeamPath = new([new(100, -100, 0), new(100, 0, 0), new(0, 100, 0), new(-100, 100, 0)],
                new(1, default, new(0, 0, 1), 100, Math.PI / 2)),
        };
        var operation = new ModelPartGeometryOperation(new(1, 11, 14, operand.Id, "", 0), operand);

        var stock = Assert.IsType<ModelRoundPolybeamGeometry>(operand.ResolveRoundPolybeamGeometry());
        var cut = Assert.IsType<ModelRoundPolybeamCutGeometry>(operation.ResolveRoundPolybeamCutGeometry());
        Assert.Equal(new ModelRoundSection(60, 54), stock.Section);
        Assert.Equal(stock with { Section = new(60, 0) }, cut.Sweep);
        Assert.Empty(cut.TrimmingPlanes);
        Assert.Null((operation with { Relation = operation.Relation with { Type = 38 } }).ResolveRoundPolybeamCutGeometry());

        operand.StoredPlaneOperationCount = 1;
        Assert.Null(operation.ResolveRoundPolybeamCutGeometry());
        var plane = new ModelObject(16, Guid.Empty, 12, 0, 1, null, null);
        operand.PlaneOperations = [new(new(2, 12, operand.Id, plane.Id, "", 0), operand, plane,
            new(16, 1, -50, 0, 0, 0), default, new(-1, 0, 0))];
        var trimmed = Assert.IsType<ModelRoundPolybeamCutGeometry>(operation.ResolveRoundPolybeamCutGeometry());
        Assert.Equal(cut.Sweep, trimmed.Sweep);
        Assert.Equal(new ModelCutBoundaryPlane(new(-50, 0, 0), new(-1, 0, 0)), Assert.Single(trimmed.TrimmingPlanes));
    }

    [Fact]
    public void ResolvesTaperedPlanesAndAlignsOnlyTheEndContourToTheContact()
    {
        var tool = new ModelTaperedSectionGeometry(new(1, 0, 0), new(16, 0, 0), new(1, 0, 0),
            [new(1, 2, -3), new(1, 2, 3), new(1, -2, 3), new(1, -2, -3)],
            [new(16, 4, -6), new(16, 4, 6), new(16, -4, 6), new(16, -4, -6)]);
        var nominal = Assert.IsType<ModelTaperedCutPrismGeometry>(tool.ResolveRectangularCutPrismGeometry());
        Assert.Equal(new ModelCutBoundaryPlane(new(1, 0, 0), new(-1, 0, 0)), nominal.Prism.StartPlane);
        Assert.Equal(new ModelCutBoundaryPlane(new(16, 0, 0), new(1, 0, 0)), nominal.Prism.EndPlane);
        Assert.Equal(tool.EndContour, nominal.EndContour);
        Assert.All(nominal.Prism.SidePlanes, plane =>
        {
            Assert.True(Distance(plane, new(8, 0, 0)) < 0);
            Assert.All(tool.StartContour.Concat(tool.EndContour), p => Assert.True(Distance(plane, p) <= 1e-12));
        });

        const double slope = 1e-5;
        var contact = new ModelCutBoundaryPlane(new(16, 0, 0), new(Math.Sqrt(1 - slope * slope), slope, 0));
        var aligned = Assert.IsType<ModelTaperedCutPrismGeometry>(tool.ResolveRectangularCutPrismGeometry(contact));
        Assert.Equal(nominal.Prism.StartPlane, aligned.Prism.StartPlane);
        Assert.Equal(contact, aligned.Prism.EndPlane);
        Assert.True(aligned.EndContour[0].X < 16 && aligned.EndContour[2].X > 16);
        Assert.All(aligned.EndContour, p => Assert.Equal(0, Distance(contact, p), 12));
        Assert.Null(tool.ResolveRectangularCutPrismGeometry(contact with { Origin = new(16.001, 0, 0) }));
        Assert.Null(tool.ResolveRectangularCutPrismGeometry(contact with { Normal = new(-1, 0, 0) }));
    }

    private static ModelPlateGeometry Plate(ModelVector3D[] outline, ModelPlateArc[]? arcs = null) =>
        new(10, new(0, 1, 0), outline, outline.Select(p => p with { Y = 8 }).ToArray(), arcs);

    private static double Distance(ModelCutBoundaryPlane plane, ModelVector3D point) =>
        (point.X - plane.Origin.X) * plane.Normal.X + (point.Y - plane.Origin.Y) * plane.Normal.Y +
        (point.Z - plane.Origin.Z) * plane.Normal.Z;
}
