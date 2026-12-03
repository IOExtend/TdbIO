using TdbIO.Internal;
using Xunit;

namespace TdbIO.Tests;

public sealed class GeneratedReinforcementSplitEndLoopTests
{
    private static readonly ModelReinforcementFrame Frame =
        new(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));

    [Fact]
    public void RoundsBothBendsAndPreservesTheTwoDistinctLapEnds()
    {
        var path = Assert.IsType<ModelReinforcementPath>(
            GeneratedReinforcementLegSurfaceReader.ReadSplitEndLoopPath(Frame, -40, 40, 100, 12, 20, 25, 10));

        Assert.Equal(new ModelVector3D(40, 25, 12), path.Vertices[0]);
        Assert.Equal(new ModelVector3D(40, 90, 12), path.Vertices[1]);
        Assert.Equal(new ModelVector3D(30, 100, 12), path.Vertices[2]);
        Assert.Equal(new ModelVector3D(-30, 100, 12), path.Vertices[3]);
        Assert.Equal(new ModelVector3D(-40, 90, 12), path.Vertices[4]);
        Assert.Equal(new ModelVector3D(-40, 20, 12), path.Vertices[5]);
        Assert.Collection(path.Arcs,
            arc => Assert.Equal(new ModelVector3D(30, 90, 12), arc.Center),
            arc => Assert.Equal(new ModelVector3D(-30, 90, 12), arc.Center));
        Assert.All(path.Arcs, arc => Assert.Equal(Math.PI / 2, arc.SweepRadians, 12));
    }

    [Fact]
    public void RejectsAnEndLoopWithInsufficientBendClearance()
    {
        Assert.Null(GeneratedReinforcementLegSurfaceReader.ReadSplitEndLoopPath(Frame, -8, 8, 100, 0, 20, 20, 10));
    }
}
