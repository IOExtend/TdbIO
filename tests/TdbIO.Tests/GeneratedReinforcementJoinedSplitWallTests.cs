using TdbIO.Internal;
using Xunit;

namespace TdbIO.Tests;

public sealed class GeneratedReinforcementJoinedSplitWallTests
{
    [Fact]
    public void TrimsAnObliqueStraightLegAtTheWallEnd()
    {
        var end = GeneratedReinforcementLegSurfaceReader.ReadJoinedAxisEnd(
            new(0, 0, 0), 30, 0, new(new(0, 40, 0), new(0, 1, 0)), 2, 4, 4);

        Assert.True(end.HasValue);
        Assert.Equal(27.6, end.Value.X, 12);
        Assert.Equal(36.8, end.Value.Y, 12);
        Assert.Equal(0, end.Value.Z);
    }

    [Fact]
    public void UsesTheLevelBeforeTheLapShiftToFindTheDirectionAtASlopedCut()
    {
        var end = GeneratedReinforcementLegSurfaceReader.ReadJoinedAxisEnd(
            new(0, 0, 0), 15, 12, new(new(0, 20, 0), new(0, 0.6, -0.8)), 2, 12, 12);

        Assert.True(end.HasValue);
        double radiusProjection = 6 * Math.Sqrt(1 - 0.48 * 0.48);
        double y = 36 - (2 + radiusProjection) / 0.6;
        Assert.Equal(y, end.Value.Y, 12);
        Assert.Equal(y * 0.75, end.Value.X, 12);
        Assert.Equal(12, end.Value.Z);
    }

    [Fact]
    public void RejectsAPlaneWithoutALongitudinalLimit()
    {
        Assert.Null(GeneratedReinforcementLegSurfaceReader.ReadJoinedAxisEnd(
            new(0, 0, 0), 15, 12, new(new(0, 14, 0), new(0, 0, 1)), 2, 12, 0));
    }

    [Fact]
    public void ProjectsTheLapFromTheLevelBeforeTheShift()
    {
        var limit = new ModelCutBoundaryPlane(new(0, 20, 0), new(0, 0.6, -0.8));
        var end = GeneratedReinforcementLegSurfaceReader.ProjectJoinedLap(new(0, 0, 0), 15, 12, limit, 12, 10);
        Assert.True(end.HasValue);
        Assert.Equal(8, end.Value, 12);
    }
}
