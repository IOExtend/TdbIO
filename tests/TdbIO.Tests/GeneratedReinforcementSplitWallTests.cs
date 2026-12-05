using System.Text;
using Xunit;

namespace TdbIO.Tests;

public sealed class GeneratedReinforcementSplitWallTests
{
    [Theory]
    [InlineData(-12)]
    [InlineData(12)]
    public void TranslatesStraightAxisBetweenStepAndSplitEnd(double x)
    {
        var geometry = Assert.IsType<ModelReinforcementBarGeometry>(
            CreateGroup(x).ResolveSplitLegSurfaceBarGeometry(Catalog()));

        Assert.Equal(4, geometry.ActualDiameter);
        Assert.Equal(new ModelVector3D(x, 22, 12), geometry.Path.Vertices[0]);
        Assert.Equal(new ModelVector3D(x, 98, 12), geometry.Path.Vertices[1]);
        Assert.Empty(geometry.Path.Arcs);
        Assert.NotNull(geometry.Placement);
        Assert.Equal(2, geometry.Placement.BarCount);
        Assert.Equal(new ModelVector3D(0, 0, 12), geometry.Placement.GetOffset(1));
    }

    [Fact]
    public void RejectsExtentOrSplitterInconsistentWithTheSteppedWall()
    {
        var group = CreateGroup(-12);
        var catalog = Catalog();
        var bounds = group.StoredBounds!.Value;

        group.StoredBounds = bounds with { Min = bounds.Min with { Y = 21 } };
        Assert.Null(group.ResolveSplitLegSurfaceBarGeometry(catalog));
        group.StoredBounds = bounds with { Min = bounds.Min with { Z = 0 }, Max = bounds.Max with { Z = 12 } };
        Assert.Null(group.ResolveSplitLegSurfaceBarGeometry(catalog));
        group.StoredBounds = bounds;

        var source = group.Source!;
        source.RebarModifiers[0].StoredSplitterSettings = new(10, 1, 3, 0);
        Assert.Null(group.ResolveSplitLegSurfaceBarGeometry(catalog));
        source.RebarModifiers = [source.RebarModifiers[1]];
        Assert.Null(group.ResolveSplitLegSurfaceBarGeometry(catalog));
    }

    [Theory]
    [InlineData(-12)]
    [InlineData(12)]
    public void ResolvesEveryOtherBarInAConstantWallSection(double x)
    {
        var group = CreateStaggeredGroup(x);
        var catalog = Catalog();
        var geometry = Assert.IsType<ModelReinforcementBarGeometry>(
            group.ResolveStaggeredLegSurfaceBarGeometry(catalog));

        Assert.Equal(new ModelVector3D(x, 22, -20), geometry.Path.Vertices[0]);
        Assert.Equal(new ModelVector3D(x, 98, -20), geometry.Path.Vertices[1]);
        Assert.NotNull(geometry.Placement);
        Assert.Equal(new ModelVector3D(0, 0, 24), geometry.Placement.GetOffset(1));
        Assert.Null(group.ResolveSplitLegSurfaceBarGeometry(catalog));
    }

    [Fact]
    public void RejectsAChangingWallSectionAndAnUnmatchedStaggeredSplitter()
    {
        var group = CreateStaggeredGroup(-12);
        var catalog = Catalog();
        var bounds = group.StoredBounds!.Value;

        group.StoredBounds = bounds with { Min = bounds.Min with { Z = 4 }, Max = bounds.Max with { Z = 28 } };
        Assert.Null(group.ResolveStaggeredLegSurfaceBarGeometry(catalog));
        group.StoredBounds = bounds;

        var remote = group.Source!.RebarModifiers[^1];
        remote.ModelLine = remote.ModelLine.Select(point => point with { Y = point.Y - 2 }).ToArray();
        Assert.Null(group.ResolveStaggeredLegSurfaceBarGeometry(catalog));
    }

    private static ModelGeneratedReinforcementGroup CreateStaggeredGroup(double x)
    {
        var group = CreateGroup(x);
        var source = group.Source!;
        var center = new ModelVector3D(0, -120, -40);
        var start = new ModelVector3D(100, -120, -40);
        var end = new ModelVector3D(0, -20, -40);
        var parent = new ModelPart(4, Guid.Empty, 2, 2, 0, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, start.X, start.Y, start.Z), new(2, end.X, end.Y, end.Z), 100 * Math.PI / 2, null)
        {
            LocalFrame = new(default, new(1, new(1, 0, 0), new(0, 1, 0))),
            RectangularSection = new(80, 20),
            PolybeamRectangularPlacement = new(40, 0),
            PolybeamPath = new([start, end], new(0, center, new(0, 0, 1), 100, Math.PI / 2)),
        };

        var outer = Side(110, 1);
        var inner = Side(90, -1);
        source.LegSurfaces = [.. source.LegSurfaces, outer.Surface, inner.Surface];
        source.LegSurfaceIds = [.. source.LegSurfaceIds, 18, 19];
        source.RebarModifiers = [.. source.RebarModifiers, outer.Splitter, inner.Splitter];
        source.ModifierIds = [.. source.ModifierIds, 20, 21];
        group.StoredBounds = new(new(x, 22, -20), new(x, 98, 4));
        return group;

        (ModelRebarLegSurface Surface, ModelRebarModifier Splitter) Side(double radius, int sign)
        {
            var (sine, cosine) = Math.SinCos(3 * Math.PI / 16);
            double apothem = radius * Math.Cos(Math.PI / 16);
            var point = new ModelVector3D(cosine * apothem, center.Y + sine * apothem, 0);
            return (new(default, 0, null, null)
            {
                ParentPart = parent, LayerNumber = 3,
                StoredPick = new(point, new(sign * cosine, sign * sine, 0)),
            }, new(default, 0, null, null)
            {
                ModelLine = [point with { Z = -40 }, point with { Z = 40 }],
                StoredSplitterSettings = new(10, 2, 3, 120),
            });
        }
    }

    private static ModelGeneratedReinforcementGroup CreateGroup(double x)
    {
        var frame = new ModelReinforcementFrame(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));
        var part = new ModelPart(2, Guid.Empty, 2, 0, 0, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, 0, 0, 0), new(2, 0, 100, 0), 100, null)
        {
            LocalFrame = new(default, new(1, new(0, 1, 0), new(-1, 0, 0))),
            RectangularSection = new(40, 80),
            RectangularSectionPlacement = default(ModelRectangularSectionPlacement),
        };
        var cutter = new ModelPart(3, Guid.Empty, 11, 1, 0, null, null, "", "", "", "", 1, 0, 0, "",
            null, null, 0, null)
        {
            CenteredPlateGeometry = new(60, new(1, 0, 0), CutFace(-30), CutFace(30)),
        };
        part.GeometryOperations = [new(new(1, 11, part.Id, cutter.Id, "", 0), cutter)];
        var source = new ModelReinforcement(default, 0, null, null, null)
        {
            LegSurfaceIds = [13, 14, 15],
            LegSurfaces = [Surface(2, new(50, 20, 0), new(0, 1, 0)),
                Surface(1, new(100, 0, 0), new(1, 0, 0)), Surface(2, new(50, -20, 0), new(0, -1, 0))],
            ModifierIds = [16, 17],
            RebarModifiers = [Splitter(-20, 1), Splitter(20, 0)],
            StoredSubtype9Definition = new(new(10, null, "Steel", "4", null, 0), [],
                [new ReinforcementSubtype9Element(11, 12, [new(new(0, 100, -40), 0), new(new(0, 100, 40), 0)])
                {
                    StoredSettings = new(20, 21, 22, 1, 1, [4, 8, 12]),
                }])
            {
                StoredFrame = frame,
            },
        };
        return new(default, 0, null, null)
        {
            Source = source,
            Members = [new(30, null, null), new(31, null, null)],
            StoredBounds = new(new(x, 22, 12), new(x, 98, 24)),
        };

        ModelRebarLegSurface Surface(int layer, ModelVector3D point, ModelVector3D normal) =>
            new(default, 0, null, null) { LayerNumber = layer, ParentPart = part, StoredPick = new(point, normal) };

        static ModelRebarModifier Splitter(double side, int lapSide) => new(default, 0, null, null)
        {
            ModelLine = [new(side, 100, -40), new(side, 100, 40)],
            StoredSplitterSettings = new(10, lapSide, 0, 0),
        };

        static ModelVector3D[] CutFace(double depth) =>
            [new(depth, -5, 14), new(depth, 20, 14), new(depth, 20, 45), new(depth, -5, 45)];
    }

    private static ReinforcementCatalog Catalog()
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes("Series Steel 4 main 4 4"));
        return ReinforcementCatalog.Read(stream);
    }
}
