using TdbIO.Internal;
using Xunit;

namespace TdbIO.Tests;

public class DrawingBoltPatternTests
{
    [Fact]
    public void MatchesTheMirroredPatternAndProjectsTheSavedCentersOntoTheViewPlane()
    {
        var first = new DrawingPoint2D(0, 0);
        var second = new DrawingPoint2D(5, -2.5);
        var graphics = Graphics(HalfCircle(first), HalfCircle(second), HalfCircle(first));

        var centers = Assert.IsAssignableFrom<IReadOnlyList<DrawingBoltCenter>>(
            DrawingBoltPatternReader.Match(View(), [graphics], Bolt()));

        Assert.Equal([first, second], centers.Select(center => center.ViewPoint));
        Assert.Equal([new DrawingPoint3D(0, 0, 100), new DrawingPoint3D(10, -5, 100)],
            centers.Select(center => center.ModelPlanePoint));
    }

    [Fact]
    public void DoesNotMatchAPartialOrDifferentPattern()
    {
        var first = HalfCircle(new DrawingPoint2D(0, 0));
        var other = HalfCircle(new DrawingPoint2D(5, -3));

        Assert.Null(DrawingBoltPatternReader.Match(View(), [Graphics(first)], Bolt()));
        Assert.Null(DrawingBoltPatternReader.Match(View(), [Graphics(first, other)], Bolt()));
    }

    [Fact]
    public void DerivesCentersForSignedArcsAndRejectsStraightChords()
    {
        var arc = new DrawingArcSegment(new DrawingPoint2D(1, 0), new DrawingPoint2D(0, 1),
            (float)(Math.Tan(Math.PI / 8) / 2));
        var center = Assert.IsType<DrawingPoint2D>(arc.GetCenter());
        Assert.InRange(double.Hypot(center.X, center.Y), 0, 1e-7);
        var reversed = new DrawingArcSegment(arc.End, arc.Start, -arc.SagittaRatio);
        Assert.Equal(arc.GetCenter(), reversed.GetCenter());
        Assert.Null((arc with { SagittaRatio = 0 }).GetCenter());
    }

    private static DrawingSnapshotViewHeader View() => new(144, 7, default, 2, 1, 265)
    {
        CoordinateSystem = new(new(0, 0, 100), new(1, 0, 100), new(0, 1, 100))
    };

    private static ModelBolt Bolt() => new(20, Guid.Empty, 10, 1, 0, null, null,
        new(0, 0, 0, 0), new(0, 90, 0, 0), [], [])
    {
        StoredPointList = new(21, [new(new(0, 0, 0), 0), new(new(10, 5, 0), 0)])
    };

    private static DrawingArcSegment HalfCircle(DrawingPoint2D center) =>
        new(new(center.X - 1, center.Y), new(center.X + 1, center.Y), 0.5f);

    private static DrawingSnapshotGraphicObject Graphics(params DrawingArcSegment[] arcs) =>
        new(0, 23, 3, [], default, arcs, null, null, null, null, null, null);
}
