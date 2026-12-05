using TdbIO.Internal;
using Xunit;
using static TdbIO.Internal.GeneratedReinforcementLegSurfaceReader;

namespace TdbIO.Tests;

public sealed class GeneratedReinforcementCurvedStirrupTests
{
    private static readonly StirrupFacet Inner = new(new(30, 0, -5), new(30, 0, 35), new(-1, 0, 0));
    private static readonly StirrupFacet Outer = new(new(60, 0, -5), new(60, 0, 65), new(1, 0, 0));

    [Fact]
    public void MeasuresCoverAlongTheFacetNormal()
    {
        var ray = new ModelVector3D(0.8, 0, 0.6);
        var inner = FindStirrupRadius([Inner], default, ray, 4);
        var outer = FindStirrupRadius([Outer], default, ray, 4);

        Assert.True(inner.HasValue && outer.HasValue);
        Assert.Equal(42.5, inner.Value, 12);
        Assert.Equal(70, outer.Value, 12);
    }

    [Fact]
    public void RejectsTheExtensionOfAFacetAndAmbiguousIntersections()
    {
        Assert.Null(FindStirrupRadius([Inner], default, new(0.6, 0, 0.8), 4));
        Assert.Null(FindStirrupRadius([Inner, Inner], default, new(0.8, 0, 0.6), 4));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void BuildsAPathAtEveryRadialStationWhenTheBodyMatchesTheStoredBounds(double lastStationError, bool resolves)
    {
        var x = new ModelVector3D(1, 0, 0);
        var y = new ModelVector3D(0, 1, 0);
        var z = new ModelVector3D(0, 0, 1);
        var frame = new ModelReinforcementFrame(default, x, y, z);
        var arc = new GeneratedReinforcementFacetedGuideReader.ArcGuide(default, x, z, 1000, 215);
        StirrupFacet[] inner = [new(new(1000, 0, -20), new(1000, 0, 60), new(-1, 0, 0)),
            new(new(1000, 0, 60), new(1000, 0, 215), new(-1, 0, 0))];
        StirrupFacet[] outer = [new(new(1200, 0, -20), new(1200, 0, 80), x),
            new(new(1200, 0, 80), new(1200, 0, 260), x)];
        var bounds = new ReinforcementGroupBounds(new(1020, 20, 0),
            new(1180, 180, 1180 * Math.Tan(0.2) + lastStationError));

        var paths = BuildCurvedStirrupPaths((arc, 3, 100, 20), inner, outer, bounds, frame, (14, 37, 37, 60));

        if (!resolves)
        {
            Assert.Null(paths);
            return;
        }
        Assert.NotNull(paths);
        Assert.Equal(3, paths.Count);
        Assert.All(paths, path => Assert.Equal(7, path.Arcs.Count));
        var tip = paths[^1].Vertices[0];
        Assert.Equal(0.2, Math.Atan2(tip.Z, tip.X), 12);
    }
}
