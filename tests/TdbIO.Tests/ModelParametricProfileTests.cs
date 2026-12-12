using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ModelParametricProfileTests
{
    [Theory]
    [InlineData("HI400-15-20*300", ModelParametricProfileFamily.WeldedI, new[] { 400d, 15, 20, 300 }, 400, 300, 12, 17400)]
    [InlineData("HI500-12-25*250-15*350", ModelParametricProfileFamily.WeldedI, new[] { 500d, 12, 25, 250, 15, 350 }, 500, 350, 12, 17020)]
    [InlineData("HI 300.5-8-10.25*150", ModelParametricProfileFamily.WeldedI, new[] { 300.5, 8, 10.25, 150 }, 300.5, 150, 12, 5315)]
    [InlineData("T200-10-15-150", ModelParametricProfileFamily.T, new[] { 200d, 10, 15, 150 }, 200, 150, 8, 4100)]
    [InlineData("C200*60*3", ModelParametricProfileFamily.C, new[] { 200d, 60, 3 }, 200, 60, 8, 942)]
    [InlineData("Z200*60*3", ModelParametricProfileFamily.Z, new[] { 200d, 60, 3 }, 200, 60, 8, 771)]
    public void ParsesTheNameAndBuildsAClosedOutlineCentredOnItsEnvelope(string name, ModelParametricProfileFamily family,
        double[] values, double height, double width, int vertices, double area)
    {
        Assert.True(ModelParametricProfile.TryParse(name, out var profile));
        Assert.Equal(family, profile.Family);
        Assert.Equal(values, profile.Values);
        Assert.Equal(new ProfileCatalogDimensions(height, width), profile.Dimensions);
        Assert.Null(profile.Outline.OuterCircle);
        Assert.Empty(profile.Outline.Holes);
        Assert.Equal(vertices, profile.Outline.Boundary.Count);
        Assert.Equal(area, Area(profile.Outline.Boundary), 9);

        var xs = profile.Outline.Boundary.Select(point => point.X).ToArray();
        var ys = profile.Outline.Boundary.Select(point => point.Y).ToArray();
        Assert.Equal(width, xs.Max() - xs.Min(), 9);
        Assert.Equal(height, ys.Max() - ys.Min(), 9);
        Assert.Equal(0, xs.Max() + xs.Min(), 9);
        Assert.Equal(0, ys.Max() + ys.Min(), 9);
    }

    [Fact]
    public void PlacesTheFirstFlangeOnTopAndOrientsTheOpenSides()
    {
        Assert.True(ModelParametricProfile.TryParse("HI500-12-25*250-15*350", out var welded));
        Assert.Equal([-125d, 125], TopEdge(welded));
        Assert.True(ModelParametricProfile.TryParse("T200-10-15-150", out var tee));
        Assert.Equal([-75d, 75], TopEdge(tee));
        Assert.True(ModelParametricProfile.TryParse("C200*60*3", out var channel));
        Assert.Equal([-30d, 30], TopEdge(channel));
        Assert.Equal(2, channel.Outline.Boundary.Count(point => point.X == -27));
        Assert.Equal(4, channel.Outline.Boundary.Count(point => point.X == 30));
        Assert.True(ModelParametricProfile.TryParse("Z200*60*3", out var zed));
        Assert.Equal([-30d, 1.5], TopEdge(zed));
        Assert.Equal([-1.5, 30], zed.Outline.Boundary.Where(point => point.Y == -100).Select(point => point.X).Order());

        static IEnumerable<double> TopEdge(ModelParametricProfile profile)
        {
            double top = profile.Outline.Boundary.Max(point => point.Y);
            return profile.Outline.Boundary.Where(point => point.Y == top).Select(point => point.X).Order();
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("HI")]
    [InlineData("hi400-15-20*300")]
    [InlineData("HI400-300-20*300")]
    [InlineData("HI40-15-20*300")]
    [InlineData("HI400-300-15-20*300")]
    [InlineData("HI400-300-15-20*300-20*300")]
    [InlineData("HI400-15-20*300*5")]
    [InlineData("HI400-15-20X300")]
    [InlineData("T200-10-15")]
    [InlineData("T200-160-15-150")]
    [InlineData("T15-10-15-150")]
    [InlineData("C200*60")]
    [InlineData("C200X60X3")]
    [InlineData("C200*60*0")]
    [InlineData("C200*-60*3")]
    [InlineData("C6*60*3")]
    [InlineData("Z200*3*3")]
    [InlineData("Z200*60*3*1")]
    [InlineData("HK400-15-20*300-100")]
    [InlineData("HQ400*15-20*300-20*300-50")]
    [InlineData("CC200-3-20-60")]
    [InlineData("PHI400-300-10-20*200-20*200")]
    [InlineData("Z_VAR_A200*60*60-3-20*15")]
    public void RejectsUnsupportedOrInvalidNames(string? name)
    {
        Assert.False(ModelParametricProfile.TryParse(name, out var profile));
        Assert.Null(profile);
    }

    [Theory]
    [InlineData("HI", "400-15-20*300", 0, 0, 0f, 0f, 0, 0, true)]
    [InlineData("HI", "400-15-20*300", 1, 0, 0f, 0f, 200, 0, true)]
    [InlineData("HI", "400-15-20*300", 1, 0, 0f, 0f, 0, 0, false)]
    [InlineData("HI", "400-15-20*300", 2, 0, 10f, 0f, -210, 0, true)]
    [InlineData("HI", "400-15-20*300", 0, 0, 25f, 0f, 25, 0, true)]
    [InlineData("C", "200*60*3", 0, 1, 0f, 0f, 0, 30, true)]
    [InlineData("C", "200*60*3", 0, 2, 0f, 5f, 0, -35, true)]
    [InlineData("C", "200*60*3", 0, 1, 0f, 0f, 0, 0, false)]
    [InlineData("T", "200-10-15-150", 1, 1, 0f, 0f, 100, 75, true)]
    [InlineData("Z", "200*60*3", 0, 0, 0f, 0f, 0, 0, true)]
    [InlineData("Z", "200*60*3", 0, 1, 0f, 0f, 0, 30, true)]
    public void ResolvesTheExtrusionWhenTheStoredOriginConfirmsTheEnvelopeCentre(string prefix, string parameters,
        int plane, int depth, float heightShift, float depthShift, double frameY, double frameZ, bool resolved)
    {
        var part = Open(ParametricProfilePartDb1(prefix, parameters, plane, depth, heightShift, depthShift, frameY, frameZ));

        Assert.Equal(prefix + parameters, part.Profile);
        var profile = Assert.IsType<ModelParametricProfile>(part.ParametricProfile);
        Assert.Equal(prefix, profile.Prefix);
        var member = part.ResolveParametricProfileMemberGeometry();
        Assert.Equal(resolved, member.HasValue);
        if (member is not { } geometry)
            return;

        Assert.Same(profile.Outline, geometry.Outline);
        Assert.Equal(new ModelVector3D(0, frameY, frameZ), geometry.StartOrigin);
        Assert.Equal(new ModelVector3D(1000, frameY, frameZ), geometry.EndOrigin);
        Assert.Equal(new ModelVector3D(1, 0, 0), geometry.Axis);
        Assert.Equal(new ModelVector3D(0, 0, 1), geometry.SectionXAxis);
        Assert.Equal(new ModelVector3D(0, 1, 0), geometry.SectionYAxis);
    }

    [Theory]
    [InlineData("", "HI400-15-20*300", 2, 0)]
    [InlineData("HI", "400-300-15-20*300", 2, 0)]
    [InlineData("HK", "400-15-20*300-100", 2, 0)]
    [InlineData("HI", "400-15-20*300", 11, 0)]
    public void LeavesOtherProfilesWithoutAParametricOutline(string prefix, string parameters, int type, int subtype)
    {
        var part = Open(ParametricProfilePartDb1(prefix, parameters, type: type, subtype: subtype));
        Assert.Null(part.ParametricProfile);
        Assert.Null(part.ResolveParametricProfileMemberGeometry());
    }

    [Fact]
    public void KeepsTheProfileButRejectsTheExtrusionForAnAxialOffset()
    {
        var part = Open(ParametricProfilePartDb1("HI", "400-15-20*300", startOffset: 10));
        Assert.NotNull(part.ParametricProfile);
        Assert.Null(part.ResolveParametricProfileMemberGeometry());
    }

    private static ModelPart Open(byte[] payload)
    {
        using var stream = new MemoryStream(payload);
        return Assert.Single(Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel().Parts);
    }

    private static double Area(IReadOnlyList<ProfileCatalogPoint> points)
    {
        double twice = 0;
        for (int i = 0; i < points.Count; i++)
        {
            var (a, b) = (points[i], points[(i + 1) % points.Count]);
            twice += a.X * b.Y - b.X * a.Y;
        }
        return twice / 2;
    }
}
