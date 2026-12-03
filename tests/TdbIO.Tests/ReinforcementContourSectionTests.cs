using Xunit;

namespace TdbIO.Tests;

public sealed class ReinforcementContourSectionTests
{
    [Fact]
    public void IntersectsEveryContourInStoredOrderAlongOneStraightGuide()
    {
        var bottom = Quad(10, new(-10, 0, 5), new(10, 0, 5), new(10, 20, 5), new(-10, 20, 5));
        var side = Quad(11, new(10, 0, 5), new(10, 0, 15), new(10, 20, 15), new(10, 20, 5));
        var definition = WithContours(bottom, side);

        Assert.Equal(
            [new ReinforcementContourSectionSegment(10, new(10, 5, 5), new(-10, 5, 5)),
             new ReinforcementContourSectionSegment(11, new(10, 5, 15), new(10, 5, 5))],
            definition.ResolveContourSection(0.25));
        Assert.Equal(new ReinforcementContourSectionSegment(10, new(-10, 0, 5), new(10, 0, 5)),
            definition.ResolveContourSection(0)![0]);
    }

    [Fact]
    public void ReturnsNoSectionForDisjointContoursOrATouchAtOneVertex()
    {
        var disjoint = Quad(10, new(-10, 30, 0), new(10, 30, 0), new(10, 50, 0), new(-10, 50, 0));
        var tangent = Quad(11, new(0, 10, 1), new(10, 20, 1), new(0, 30, 1), new(-10, 20, 1));

        Assert.Empty(WithContours(disjoint, tangent).ResolveContourSection(0.5)!);
    }

    [Fact]
    public void HandlesASectionThroughTwoVerticesWithoutDuplicateEndpoints()
    {
        var diamond = Quad(10, new(0, 0, 1), new(10, 10, 1), new(0, 20, 1), new(-10, 10, 1));
        var section = Assert.Single(WithContours(diamond).ResolveContourSection(0.5)!);

        Assert.Equal(new ReinforcementContourSectionSegment(10, new(10, 10, 1), new(-10, 10, 1)), section);
    }

    [Fact]
    public void LeavesNonplanarConcaveAndCoplanarContoursUnresolved()
    {
        var warped = Quad(10, new(0, 0, 0), new(10, 0, 0), new(10, 20, 1), new(0, 20, 0));
        var concave = Quad(11, new(0, 0, 0), new(10, 0, 0), new(1, 1, 0), new(0, 20, 0));
        var coplanar = Quad(12, new(0, 10, 0), new(10, 10, 0), new(10, 10, 10), new(0, 10, 10));

        Assert.Null(WithContours(warped).ResolveContourSection(0.5));
        Assert.Null(WithContours(concave).ResolveContourSection(0.5));
        Assert.Null(WithContours(coplanar).ResolveContourSection(0.5));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1.1)]
    [InlineData(double.NaN)]
    public void RejectsPositionsOutsideTheGuide(double fraction)
    {
        var definition = WithContours();

        Assert.Throws<ArgumentOutOfRangeException>(() => definition.ResolveContourSection(fraction));
    }

    private static ModelReinforcementSubtype9Definition WithContours(params ReinforcementSubtype9Element[] contours) =>
        new(null, contours, [new(20, 0, [new(default, 0), new(new ModelVector3D(0, 20, 0), 0)])]);

    private static ReinforcementSubtype9Element Quad(int id, ModelVector3D a, ModelVector3D b, ModelVector3D c, ModelVector3D d) =>
        new(id, 0, [new(a, 0), new(b, 0), new(c, 0), new(d, 0)]);
}
