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
        var inner = FindStirrupFacet([Inner], default, ray, 4);
        var outer = FindStirrupFacet([Outer], default, ray, 4);

        Assert.True(inner.HasValue && outer.HasValue);
        Assert.Equal(42.5, inner.Value.Radius, 12);
        Assert.Equal(70, outer.Value.Radius, 12);
    }

    [Fact]
    public void RejectsTheExtensionOfAFacetAndAmbiguousIntersections()
    {
        Assert.Null(FindStirrupFacet([Inner], default, new(0.6, 0, 0.8), 4));
        Assert.Null(FindStirrupFacet([Inner, Inner], default, new(0.8, 0, 0.6), 4));
    }
}
