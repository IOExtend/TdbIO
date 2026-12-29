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
        Assert.Equal(65, Assert.Single(CircularArcSampling.MaxArcStretches(radii, active, distinct)), 12);
    }

    [Theory]
    [InlineData(64)]
    [InlineData(65)]
    public void IgnoresThePerpendicularAxisOnBothSidesOfTheDistinctTransformLimit(int count)
    {
        var radii = new[] { (X: new Vector3d(0.002, 0, 0), Y: new Vector3d(0, 0.002, 0)) };
        var rotations = Enumerable.Range(0, count).Select(index =>
        {
            var (sin, cos) = Math.SinCos(Math.Tau * index / count);
            return new CircularArcSampling.LinearAxes(new Vector3d(1000 * cos, 1000 * sin, 0),
                new Vector3d(-1000 * sin, 1000 * cos, 0), new Vector3d(0, 0, 1_000_000));
        });
        Assert.Equal(1000, Assert.Single(CircularArcSampling.MaxArcStretches(radii, [true], rotations)), 9);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1_000_000)]
    public void NeverFallsBelowTheStretchOfAnyComposedTransform(double axisRatio)
    {
        var random = new Random(214);
        for (int round = 0; round < 50; round++)
        {
            var placements = Enumerable.Range(0, 40).Select(_ => Axes()).ToArray();
            var hosts = Enumerable.Range(0, 3).Select(_ => Axes()).ToArray();
            var radii = Enumerable.Range(0, 8).Select(_ => (X: Vector(), Y: Vector())).ToArray();
            double[] scales = CircularArcSampling.MaxArcStretches(radii, [.. radii.Select(_ => true)], placements, hosts);

            for (int arc = 0; arc < radii.Length; arc++)
            {
                var (x, y) = radii[arc];
                double placed = scales[arc] * CircularArcSampling.MaxStretch(x, y, Vector3d.Zero);
                foreach (var host in hosts)
                {
                    foreach (var placement in placements)
                    {
                        double actual = SpectralNorm(host.Apply(placement.Apply(x)), host.Apply(placement.Apply(y)));
                        Assert.True(placed >= actual * (1 - 1e-9), $"round {round}, arc {arc}: {placed} < {actual}");
                    }
                }
            }
        }

        Vector3d Vector() => new(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5);
        CircularArcSampling.LinearAxes Axes() => new(Vector(), Vector(), Vector() * axisRatio);
        static double SpectralNorm(Vector3d u, Vector3d v)
        {
            double a = Vector3d.Dot(u, u), b = Vector3d.Dot(u, v), c = Vector3d.Dot(v, v);
            return Math.Sqrt((a + c) / 2 + Math.Sqrt((a - c) * (a - c) / 4 + b * b));
        }
    }
}
