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

    private static ModelPart RectangularMember(double widthOffset) =>
        new(14, Guid.Empty, 2, 0, 1, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, 1, 0, 0), new(2, 9, 0, 0), 0, null)
        {
            LocalFrame = new(new(1, 0, 0), new(1, new(1, 0, 0), new(0, 1, 0))),
            RectangularSection = new(6, 4),
            RectangularSectionPlacement = new(0.5, -0.5, 1, widthOffset)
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
