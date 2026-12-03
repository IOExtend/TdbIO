using TdbIO.Internal;
using Xunit;

namespace TdbIO.Tests;

public sealed class GeneratedReinforcementSplitArcTests
{
    private static readonly ModelReinforcementFrame Frame =
        new(new(50, 30, -6), new(0, 1, 0), new(-1, 0, 0), new(0, 0, 1));
    private static readonly ModelVector3D Center = new(100, -25, 0);
    private static readonly ReinforcementGroupBounds Bounds = new(new(96, -29, 7), new(97, -28, 17));

    [Fact]
    public void UsesTheOpposingCornersAndTheWallCenterInTheSourceFrame()
    {
        var path = Assert.IsType<ModelReinforcementPath>(
            GeneratedReinforcementLegSurfaceReader.ReadSplitArcFromBounds(Frame, Bounds, Center, 5));

        Assert.Equal(new ModelVector3D(78, 126, 1), path.Vertices[0]);
        Assert.Equal(new ModelVector3D(79, 127, 1), path.Vertices[1]);
        var arc = Assert.Single(path.Arcs);
        Assert.Equal(new ModelVector3D(75, 130, 1), arc.Center);
        Assert.Equal(new ModelVector3D(0, 0, 1), arc.Normal);
        Assert.Equal(5, arc.Radius);
        Assert.Equal(Math.Atan2(7, 24), arc.SweepRadians, 12);
    }

    [Fact]
    public void RejectsAnInconsistentRadiusOrAnExtentCrossingTheCenter()
    {
        Assert.Null(GeneratedReinforcementLegSurfaceReader.ReadSplitArcFromBounds(Frame, Bounds, Center, 6));
        var acrossCenter = Bounds with { Max = Bounds.Max with { X = Center.X + 1 } };
        Assert.Null(GeneratedReinforcementLegSurfaceReader.ReadSplitArcFromBounds(Frame, acrossCenter, Center, 5));
    }
}
