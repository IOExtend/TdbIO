using IOScene;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed class CircularArcSamplingTests
{
    [Fact]
    public void DeduplicatesPlacementTransformsAndCapsDistinctTransformWork()
    {
        var radii = new[] { (X: new Vector3d(1, 0, 0), Y: new Vector3d(0, 1, 0)) };
        bool[] active = [true];
        var repeated = Enumerable.Repeat(new CircularArcSampling.LinearAxes(
            new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 100)), 10_000);
        Assert.Equal(1, Assert.Single(CircularArcSampling.MaxArcStretches(radii, active, repeated)), 12);

        var distinct = Enumerable.Range(1, 65).Select(index => new CircularArcSampling.LinearAxes(
            new Vector3d(index, 0, 0), new Vector3d(0, index, 0), new Vector3d(0, 0, index == 65 ? 100 : 1)));
        Assert.Equal(100, Assert.Single(CircularArcSampling.MaxArcStretches(radii, active, distinct)), 12);
    }
}
