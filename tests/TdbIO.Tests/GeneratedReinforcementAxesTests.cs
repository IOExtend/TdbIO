using Xunit;

namespace TdbIO.Tests;

public sealed class GeneratedReinforcementAxesTests
{
    [Theory]
    [InlineData(285)]
    [InlineData(310)]
    public void UsesSavedEndForFullOrShortFinalIntervals(double endX)
    {
        var group = CreateGroup(endX);
        var axes = Assert.IsType<ModelGeneratedReinforcementAxes>(group.ResolveStraightAxes());

        Assert.Equal([new ModelVector3D(985, 2010, 3020), new ModelVector3D(985, 2010, 3080)],
            axes.ReferencePath.Vertices);
        Assert.Empty(axes.ReferencePath.Arcs);
        Assert.Equal(4, axes.Placement.BarCount);
        Assert.Equal([0, 100, 200, endX - 10],
            Enumerable.Range(0, 4).Select(i => axes.Placement.GetOffset(i).Y));
        Assert.Equal(new ModelVector3D(0, endX - 10, 0), axes.Placement.LastOffset);
    }

    [Fact]
    public void UsesSavedExtentOnlyWhenAllSourceCutsLeaveItOnTheRetainedSide()
    {
        var group = CreateGroup(285);
        var source = group.Source!;
        source.StoredPlaneOperationCount = 1;
        source.PlaneOperations = [Cut(source, 2400)];
        Assert.NotNull(group.ResolveStraightAxes());

        source.PlaneOperations = [Cut(source, 2250)];
        Assert.Null(group.ResolveStraightAxes());

        source.PlaneOperations = [];
        Assert.Null(group.ResolveStraightAxes());
    }

    [Theory]
    [InlineData(210)]
    [InlineData(311)]
    public void LeavesBoundsInconsistentWithTheMemberCountAndSpacingUnresolved(double endX)
    {
        Assert.Null(CreateGroup(endX).ResolveStraightAxes());
    }

    private static ModelGeneratedReinforcementGroup CreateGroup(double endX)
    {
        var face = new ReinforcementSubtype9Element(90, 91,
            [new(new(0, 5, 0), 0), new(new(400, 5, 0), 0), new(new(400, 5, 100), 0), new(new(0, 5, 100), 0)]);
        var guide = new ReinforcementSubtype9Element(92, 93, [new(new(0, 5, 0), 0), new(new(400, 5, 0), 0)])
        {
            StoredSettings = new ReinforcementSubtype9Settings(94, 95, 96, 1, 1, [0, 0, 100]),
        };
        var source = new ModelReinforcement(default(ObjectRow) with { Id = 20, Type = 47, Subtype = 9 }, 0, null, null, null)
        {
            StoredSubtype9Definition = new(null, [face], [guide])
            {
                StoredFrame = new(new(1000, 2000, 3000), new(0, 1, 0), new(-1, 0, 0), new(0, 0, 1)),
            },
        };
        return new ModelGeneratedReinforcementGroup(default(ObjectRow) with { Id = 30, Type = 10247 }, 0, null, null)
        {
            Source = source,
            StoredBounds = new ReinforcementGroupBounds(new(10, 15, 20), new(endX, 15, 80)),
            Members = [new(1, null, null), new(2, null, null), new(3, null, null), new(4, null, null)],
        };
    }

    private static ModelPlaneOperation Cut(ModelReinforcement target, double y)
    {
        var operand = new ModelObject(40, Guid.Empty, 12, 0, 0, null, null);
        return new ModelPlaneOperation(new(41, 12, target.Id, operand.Id, "", 0), target, operand,
            new(operand.Id, 42, 0, y, 0, 0), new(42, new(0, 0, 1), new(1, 0, 0)), new(0, 1, 0));
    }
}
