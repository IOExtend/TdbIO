using TdbIO.Internal;
using Xunit;

namespace TdbIO.Tests;

public class ModelBoltFrameTests
{
    [Fact]
    public void ResolvesTheFrameAndAppliesPlanarOffsets()
    {
        var positioning = default(PositioningRow) with { Field4 = 4, PlaneOffset = -2 };
        var bolt = Bolt(positioning, -6, -2, left: 5, right: 7, bottom: -2, top: 0, localX: 2, localY: 1);

        var frame = Assert.IsType<ModelBoltFrame>(bolt.ResolveLocalFrame());

        Assert.Equal(new ModelVector3D(4, -2, 0), frame.Origin);
        Assert.Equal(new ModelVector3D(1, 0, 0), frame.AxisX);
        Assert.Equal(new ModelVector3D(0, 1, 0), frame.AxisY);
        Assert.Equal(new ModelVector3D(0, 0, 1), frame.AxisZ);
        var pass = Assert.Single(bolt.Penetrations);
        Assert.Equal(new ModelVector3D(6, -1, -2), frame.ToModelPoint(pass.FirstLocalPoint!.Value));
        Assert.Equal(new ModelVector3D(6, -1, -6), frame.ToModelPoint(pass.SecondLocalPoint!.Value));
    }

    [Fact]
    public void UsesTheContourToDistinguishTwoOrientationsOnTheSamePlanes()
    {
        var bolt = Bolt(default, -2, 2, left: 1, right: 3, bottom: -2, top: 0, localX: 2, localY: 1);

        var frame = Assert.IsType<ModelBoltFrame>(bolt.ResolveLocalFrame());

        Assert.Equal(new ModelVector3D(0, 0, -1), frame.AxisZ);
        Assert.Equal(new ModelVector3D(2, -1, -2), frame.ToModelPoint(new(2, 1, 2)));
        var passage = Assert.Single(bolt.ResolvePlatePassages());
        Assert.Equal(new ModelVector3D(2, -1, -2), passage.First);
        Assert.Equal(new ModelVector3D(2, -1, 2), passage.Second);
    }

    [Fact]
    public void LeavesAmbiguousUnsupportedAndOutsidePlacementsUnresolved()
    {
        var ambiguous = Bolt(default, -2, 2, -5, 5, -5, 5, 0, 0);
        Assert.Null(ambiguous.ResolveLocalFrame());
        Assert.Empty(ambiguous.ResolvePlatePassages());
        Assert.Null(Bolt(default, -6, -2, 10, 20, -5, 5, 0, 0).ResolveLocalFrame());
        var depthShift = default(PositioningRow) with { DepthOffset = 1 };
        Assert.Null(Bolt(depthShift, -6, -2, -5, 5, -5, 5, 0, 0).ResolveLocalFrame());
    }

    [Fact]
    public void ExcludesPlateShapedCuttingOperands()
    {
        var bolt = Bolt(default, -6, -2, -5, 5, -5, 5, 0, 0);
        bolt.Penetrations[0].First.Part!.IsCuttingOperand = true;

        Assert.Empty(bolt.ResolvePlatePassages());
    }

    [Fact]
    public void ResolvesTheFrameFromAPlacedRectangularMember()
    {
        var position = default(PositioningRow) with { Field4 = 4, PlaneOffset = -2 };
        var member = RectangularMember(widthOffset: -4);
        var bolt = Bolt(member, position, -6, -2, localX: 2, localY: 1);

        var frame = Assert.IsType<ModelBoltFrame>(bolt.ResolveLocalFrame());

        Assert.Equal(new ModelVector3D(4, -2, 0), frame.Origin);
        Assert.Equal(new ModelVector3D(0, 0, 1), frame.AxisZ);
        Assert.Equal(new ModelVector3D(6, -1, -2), frame.ToModelPoint(bolt.Penetrations[0].FirstLocalPoint!.Value));
        Assert.Empty(bolt.ResolvePlatePassages());
    }

    [Fact]
    public void ChecksTheOtherTransverseAxisOfARectangularMember()
    {
        var bolt = Bolt(RectangularMember(widthOffset: -4), default, -2, 4, localX: 6, localY: 4);

        var frame = Assert.IsType<ModelBoltFrame>(bolt.ResolveLocalFrame());

        Assert.Equal(new ModelVector3D(0, 1, 0), frame.AxisZ);
        Assert.Equal(new ModelVector3D(6, 4, -4), frame.ToModelPoint(bolt.Penetrations[0].FirstLocalPoint!.Value));
    }

    [Fact]
    public void LeavesAmbiguousOrMismatchedRectangularMemberFramesUnresolved()
    {
        Assert.Null(Bolt(RectangularMember(widthOffset: 0), default, -2, 2, localX: 5, localY: 0).ResolveLocalFrame());
        var member = RectangularMember(widthOffset: -4);
        Assert.Null(Bolt(member, default, -6, -2, localX: 20, localY: 0).ResolveLocalFrame());
        Assert.Null(Bolt(member, default, -5, -2, localX: 5, localY: 0).ResolveLocalFrame());
    }

    [Fact]
    public void ResolvesTheFrameAgainstEitherFlatLegOfThePlacedAngle()
    {
        var part = AngleMember();
        var angle = Assert.IsType<ModelAngleMemberGeometry>(part.ResolveAngleMemberGeometry());
        Assert.Equal(new ModelVector3D(1.5, 1, -4), angle.StartCorner);
        Assert.Equal(new ModelVector3D(8.5, 1, -4), angle.EndCorner);
        Assert.Equal(15d, angle.ParametricRootRadius);

        var heightLeg = Bolt(part, default, -4, 6, localX: 5, localY: 50);
        var heightFrame = Assert.IsType<ModelBoltFrame>(heightLeg.ResolveLocalFrame());
        Assert.Equal(new ModelVector3D(0, 0, 1), heightFrame.AxisZ);
        Assert.Equal(new ModelVector3D(5, 50, 6), heightFrame.ToModelPoint(heightLeg.Penetrations[0].FirstLocalPoint!.Value));

        var widthLeg = Bolt(part, default, 1, 11, localX: 5, localY: -40);
        var widthFrame = Assert.IsType<ModelBoltFrame>(widthLeg.ResolveLocalFrame());
        Assert.Equal(new ModelVector3D(0, 1, 0), widthFrame.AxisZ);
        Assert.Equal(new ModelVector3D(5, 11, 40), widthFrame.ToModelPoint(widthLeg.Penetrations[0].FirstLocalPoint!.Value));
    }

    [Fact]
    public void LeavesAnAngleReferenceUnresolvedAtTheRootOrBeyondAnEnd()
    {
        var part = AngleMember();
        Assert.Null(Bolt(part, default, -4, 6, localX: 5, localY: 20).ResolveLocalFrame());
        Assert.Null(Bolt(part, default, -4, 6, localX: 9, localY: 50).ResolveLocalFrame());
    }

    [Fact]
    public void IntersectsIndividualAxesWithTheFlatLegsAndRoundedRootOfAnAngle()
    {
        var part = AngleMember();
        var bolt = Bolt(part, default, -4, 6, localX: 5, localY: 50,
            extraPoints: [new(new(5, 16, 0), 0), new(new(5, 5, 0), 0), new(new(5, 11, 0), 0),
                new(new(5, 1, 0), 0), new(new(5, 137, 0), 0), new(new(1.5, 50, 0), 0)]);

        Assert.Collection(bolt.ResolveBasePassages(),
            flat => Check(flat, 0, 50, 6),
            root => Check(root, 1, 16, 21 - Math.Sqrt(125)),
            toOppositeToe => Check(toOppositeToe, 2, 5, 81),
            tangent => Check(tangent, 3, 11, 21));
        Assert.Empty(bolt.ResolvePlatePassages());

        void Check(ModelBoltBasePassage passage, int index, double y, double z)
        {
            Assert.Equal(index, passage.PatternPointIndex);
            Assert.Same(part, passage.Part);
            Assert.Equal(new ModelVector3D(5, y, -4), passage.Second);
            Assert.Equal(5, passage.First.X, 12);
            Assert.Equal(y, passage.First.Y, 12);
            Assert.Equal(z, passage.First.Z, 12);
        }
    }

    [Fact]
    public void KeepsBothMaterialSegmentsWhenAnObliqueAxisCrossesTheRootOpening()
    {
        var bolt = Bolt(AngleMember(), default, -4, 6, localX: 5, localY: 50);
        var reference = Assert.IsType<AngleBoltReference>(AngleBoltReference.Read(bolt.Penetrations[0]));
        double d = Math.Sqrt(0.5);
        var frame = new ModelBoltFrame(new(5, 31, -4), new(1, 0, 0), new(0, d, d), new(0, -d, d));
        double halfGap = 5 * d;

        Assert.Collection(reference.Intersect(frame, default, 1e-5),
            upper =>
            {
                Assert.Equal(26, upper.First.Z, 12);
                Assert.Equal(11 + halfGap, upper.Second.Z, 12);
            },
            lower =>
            {
                Assert.Equal(11 - halfGap, lower.First.Z, 12);
                Assert.Equal(-4, lower.Second.Z, 12);
            });
    }

    [Fact]
    public void IntersectsEachSupportedPointWithThePlateContourInStoredOrder()
    {
        var position = default(PositioningRow) with { Field4 = 4, PlaneOffset = -2 };
        var bolt = Bolt(position, -6, -2, left: 5, right: 8, bottom: -2, top: 0, localX: 2, localY: 1,
            extraPoints: [new(new(6, 1, 0), 0), new(new(3, 2, 0), 0), new(new(3, 1, 0), 1),
                new(new(3, 1, 1), 0), new(new(double.NaN, 1, 0), 0), new(new(3, 1, 0), 0)]);

        var passages = bolt.ResolvePlatePassages();

        Assert.Collection(passages,
            reference => Check(reference, 0, 6),
            additional => Check(additional, 6, 7));

        void Check(ModelBoltPlatePassage passage, int index, double modelX)
        {
            Assert.Equal(index, passage.PatternPointIndex);
            Assert.Same(bolt.Penetrations[0].First.Part, passage.Part);
            Assert.Equal(new ModelVector3D(modelX, -1, -2), passage.First);
            Assert.Equal(new ModelVector3D(modelX, -1, -6), passage.Second);
        }
    }

    [Fact]
    public void IntersectsThePositionedRectangularMemberAndOmitsBoundaryContacts()
    {
        var part = RectangularMember(widthOffset: -4);
        var member = Assert.IsType<ModelRectangularMemberGeometry>(part.ResolveRectangularMemberGeometry());
        Assert.Equal(new ModelVector3D(1.5, 1, -4), member.StartCenter);
        Assert.Equal(new ModelVector3D(8.5, 1, -4), member.EndCenter);

        var bolt = Bolt(part, default, -6, -2, 6, 1,
            extraPoints: [new(new(1.5, 1, 0), 0), new(new(9, 1, 0), 0), new(new(7, 1, 0), 1), new(new(7, 1, 0), 0)]);

        Assert.Collection(bolt.ResolveBasePassages(),
            passage => Assert.Equal(new ModelBoltBasePassage(0, part, new(6, 1, -2), new(6, 1, -6)), passage),
            passage => Assert.Equal(new ModelBoltBasePassage(4, part, new(7, 1, -2), new(7, 1, -6)), passage));
    }

    [Fact]
    public void IntersectsBothPartKindsWhenAPlateDeterminesTheFrame()
    {
        var plate = Bolt(default, -9, -7, left: 4, right: 10, bottom: -2, top: 2, localX: 5, localY: 0).Penetrations[0];
        var member = Bolt(RectangularMember(widthOffset: -4, id: 15), default, -6, -2, 5, 0).Penetrations[0];
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0),
            [member.First, member.Second, plate.First, plate.Second], [])
        {
            StoredPositioning = default(PositioningRow),
            StoredPointList = new ModelBoltPointList(30, [new(new(5, 0, 0), 0), new(new(9, 0, 0), 0)]),
            Penetrations = [member, plate]
        };

        Assert.Collection(bolt.ResolveBasePassages(),
            passage => Assert.Equal(new ModelBoltBasePassage(0, member.First.Part!, new(5, 0, -2), new(5, 0, -6)), passage),
            passage => Assert.Equal(new ModelBoltBasePassage(0, plate.First.Part!, new(5, 0, -7), new(5, 0, -9)), passage),
            passage => Assert.Equal(new ModelBoltBasePassage(1, plate.First.Part!, new(9, 0, -7), new(9, 0, -9)), passage));
        Assert.All(bolt.ResolvePlatePassages(), passage => Assert.Same(plate.First.Part, passage.Part));
    }

    private static ModelBolt Bolt(PositioningRow position, double low, double high, double left, double right,
        double bottom, double top, double localX, double localY, GeometryListPoint[]? extraPoints = null)
    {
        var plate = new ModelPart(14, Guid.Empty, 2, 1, 1, null, null, "", "", "", "", 1, 0, 0, "",
            null, null, 0, null)
        {
            CenteredPlateGeometry = new ModelPlateGeometry(high - low, new(0, 0, 1), Face(low), Face(high))
        };

        return Bolt(plate, position, low, high, localX, localY, extraPoints);

        ModelVector3D[] Face(double z) => [new(left, bottom, z), new(right, bottom, z), new(right, top, z), new(left, top, z)];
    }

    private static ModelPart RectangularMember(double widthOffset, int id = 14) =>
        new(id, Guid.Empty, 2, 0, 1, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, 1, 0, 0), new(2, 9, 0, 0), 0, null)
        {
            LocalFrame = new(new(1, 0, 0), new(1, new(1, 0, 0), new(0, 1, 0))),
            RectangularSection = new(6, 4),
            RectangularSectionPlacement = new(0.5, -0.5, 1, widthOffset)
        };

    private static ModelPart AngleMember() =>
        new(14, Guid.Empty, 2, 0, 1, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, 1, 0, 0), new(2, 9, 0, 0), 0, null)
        {
            LocalFrame = new(new(1, 0, 0), new(1, new(1, 0, 0), new(0, 1, 0))),
            AngleSection = new(135, 85, 10),
            AngleSectionPlacement = new(0.5, -0.5, 1, -4)
        };

    private static ModelBolt Bolt(ModelPart part, PositioningRow position, double low, double high,
        double localX, double localY, GeometryListPoint[]? extraPoints = null)
    {
        var first = new ModelBoltHole(1, part.Id, part, high, 0, 0, 0, 0);
        var second = new ModelBoltHole(2, part.Id, part, low, low - high, 0, 0, 0);
        return new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0), [first, second], [])
        {
            StoredPointList = new ModelBoltPointList(30, [new(new(localX, localY, 0), 0), .. (extraPoints ?? [])]),
            StoredPositioning = position,
            Penetrations =
            [
                new(first, second) { FirstLocalPoint = new(localX, localY, high), SecondLocalPoint = new(localX, localY, low) }
            ]
        };
    }
}
