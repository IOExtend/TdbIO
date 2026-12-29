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
        Assert.InRange(Assert.Single(CircularArcSampling.MaxArcStretches(radii, active, distinct)), 65, 65 + 1e-10);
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
    [InlineData(32, 1e10)]
    [InlineData(33, 1000)]
    [InlineData(33, 1e10)]
    [InlineData(65, 1e10)]
    public void BoundsPlacedChordDeviationWhenLargeCacheAxesCancel(int count, double common)
    {
        double rootTwo = Math.Sqrt(2);
        var u = new Vector3d(0, 0, 2);
        var v = new Vector3d(rootTwo, -rootTwo, 0);
        var placements = Enumerable.Range(0, count).Select(i =>
        {
            var (sin, cos) = Math.SinCos(Math.Tau * i / count);
            return new CircularArcSampling.LinearAxes(new(common, 0, 0),
                new(common, rootTwo * cos, rootTwo * sin), new(0, -sin / 2, cos / 2));
        }).ToArray();
        double sweep = Math.PI / 2;
        double radius = CircularArcSampling.MaxStretch(u, v, Vector3d.Zero);
        double scale = Assert.Single(CircularArcSampling.MaxArcStretches([(u, v)], [true], placements, RigidHosts));
        int segments = (int)Math.Clamp(Math.Ceiling(sweep / CircularArcSampling.MaxStep(radius * scale, Math.PI / 36)), 1, 720);

        foreach (var host in RigidHosts)
        foreach (var placement in placements)
        {
            for (int i = 0; i < segments; i++)
            {
                Vector3d a = At(i), b = At(i + 1), mid = At(i + 0.5);
                Vector3d edge = b - a;
                double t = Math.Clamp(Vector3d.Dot(mid - a, edge) / Vector3d.Dot(edge, edge), 0, 1);
                Assert.InRange(Vector3d.Distance(mid, a + edge * t), 0, 0.0005);
            }

            Vector3d At(double i)
            {
                var (sin, cos) = Math.SinCos(sweep * i / segments);
                return host.Apply(placement.Apply(u * cos + v * sin));
            }
        }
        Assert.Equal(36, segments);
    }

    [Theory]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(65)]
    public void DoesNotSampleStretchThatCancelsInTheArcPlane(int count)
    {
        var placements = Enumerable.Range(0, count).Select(i =>
        {
            double length = 4096 + 4096d * i / (count - 1);
            return new CircularArcSampling.LinearAxes(new(length, 0, 0), new(length, 1 / length, 0), new(0, 0, 1));
        });
        var u = new Vector3d(0, 0, 2);
        var v = new Vector3d(Math.Sqrt(2), -Math.Sqrt(2), 0);
        double radius = CircularArcSampling.MaxStretch(u, v, Vector3d.Zero);
        double scale = Assert.Single(CircularArcSampling.MaxArcStretches([(u, v)], [true], placements, RigidHosts));
        Assert.InRange(radius * scale, 2, 2 + 1e-8);
    }

    [Fact]
    public void RotatingTheHostDoesNotSwitchToThePlacementEnvelope()
    {
        var placements = Enumerable.Range(0, 33).Select(i =>
        {
            var (sin, cos) = Math.SinCos(Math.Tau * i / 33);
            return new CircularArcSampling.LinearAxes(new(2 * cos, -sin, 0), new(2 * sin, cos, 0), new(0, 0, 1));
        }).ToArray();
        var (s, c) = Math.SinCos(0.37);
        var rotation = new CircularArcSampling.LinearAxes(new(c, s, 0), new(-s, c, 0), new(0, 0, 1));
        var radii = new[] { (X: Vector3d.UnitX, Y: Vector3d.UnitY) };
        double one = Assert.Single(CircularArcSampling.MaxArcStretches(radii, [true], placements));
        double two = Assert.Single(CircularArcSampling.MaxArcStretches(radii, [true], placements, [RigidHosts[0], rotation]));
        Assert.InRange(two, one - 1e-12, one + 1e-12);
    }

    private static CircularArcSampling.LinearAxes[] RigidHosts { get; } =
        [CircularArcSampling.LinearAxes.Identity, new(new(0, 1, 0), new(-1, 0, 0), new(0, 0, 1))];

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
