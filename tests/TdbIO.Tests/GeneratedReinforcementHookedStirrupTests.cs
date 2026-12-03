using Xunit;

namespace TdbIO.Tests;

public sealed class GeneratedReinforcementHookedStirrupTests
{
    [Fact]
    public void ResolvesTheSharedPathAndTheShiftedHookPlane()
    {
        var group = CreateGroup();
        using var input = new MemoryStream("TEST GRADE SIZE U 8 10"u8.ToArray());
        var geometry = Assert.IsType<ModelReinforcementBarGeometry>(
            group.ResolveHookedStirrupGeometry(ReinforcementCatalog.Read(input)));
        var position = Assert.IsType<ModelReinforcementGroupPlacement>(geometry.Placement);
        Assert.Equal(4, position.BarCount);
        Assert.Equal(new ModelVector3D(200, 0, 0), position.GetOffset(1));
        Assert.Equal(new ModelVector3D(600, 0, 0), position.GetOffset(3));

        var path = geometry.Path;
        Assert.Equal(5, path.Arcs.Count);
        Assert.All(path.Arcs, arc => Assert.Equal(25, arc.Radius, 8));
        Assert.Equal(new ModelVector3D(100, 280, 15), path.Vertices[0]);
        Assert.Equal(new ModelVector3D(100, 20, 45), path.Vertices[path.Arcs[2].StartVertexIndex]);
        Assert.Equal(89, path.Vertices[path.Arcs[3].StartVertexIndex + 1].X, 8);
        Assert.Equal(path.Arcs[3].StartVertexIndex + 1, path.Arcs[4].StartVertexIndex);
        Assert.Equal(Math.PI / 4, path.Arcs[4].SweepRadians, 8);
        var straight = path.Vertices[^1];
        var end = path.Vertices[^2];
        Assert.Equal(89, straight.X, 8);
        Assert.Equal(60, double.Hypot(straight.Y - end.Y, straight.Z - end.Z), 8);
    }

    [Fact]
    public void ResolvesPairedHooksAndTheSavedShortFinalInterval()
    {
        var group = CreateGroup(paired: true);
        using var input = new MemoryStream("TEST GRADE SIZE U 8 10"u8.ToArray());
        var geometry = Assert.IsType<ModelReinforcementBarGeometry>(
            group.ResolveHookedStirrupGeometry(ReinforcementCatalog.Read(input)));
        var positions = Assert.IsType<ModelReinforcementGroupPlacement>(geometry.Placement);
        Assert.Equal(new ModelVector3D(400, 0, 0), positions.GetOffset(2));
        Assert.Equal(new ModelVector3D(550, 0, 0), positions.GetOffset(3));
        var path = geometry.Path;
        Assert.Equal(7, path.Arcs.Count);
        Assert.Equal(path.Arcs[0].StartVertexIndex + 1, path.Arcs[1].StartVertexIndex);
        Assert.Equal(path.Arcs[5].StartVertexIndex + 1, path.Arcs[6].StartVertexIndex);
        Assert.Equal(100, path.Vertices[0].X, 8);
        Assert.Equal(89, path.Vertices[^1].X, 8);
    }

    [Theory]
    [InlineData(310, true)]
    [InlineData(284, false)]
    public void ResolvesObliqueBoundsAndChecksTheClippedNeighbouringFace(double neighbourY, bool supported)
    {
        var group = CreateGroup(paired: true);
        var source = group.Source!;
        var definition = source.StoredSubtype9Definition!;
        var stored = group.StoredBounds!.Value;
        var (min, max) = stored;
        var transformedCorners = new[]
        {
            Transform(min), Transform(min with { X = max.X }), Transform(min with { Y = max.Y }), Transform(max),
        };
        group.StoredBounds = new(
            new(transformedCorners.Min(p => p.X), transformedCorners.Min(p => p.Y), Transform(min).Z),
            new(transformedCorners.Max(p => p.X), transformedCorners.Max(p => p.Y), Transform(max).Z));

        var neighbour = new ReinforcementSubtype9Element(30, 0,
            [new(new(640, neighbourY, 210), 0), new(new(750, neighbourY, 210), 0),
                new(new(1000, 0, 210), 0), new(new(970, 0, 210), 0)])
        {
            LegFacePlacement = new(1, 0, false),
        };
        source.StoredSubtype9Definition = definition with
        {
            Elements8 = [..definition.Elements8.Append(neighbour).Select(TransformElement)],
            Elements12 = [..definition.Elements12.Select(TransformElement)],
        };
        source.RebarModifiers[0].ModelLine = [Transform(default), Transform(new(1000, 0, 0))];

        using var input = new MemoryStream("TEST GRADE SIZE U 8 10"u8.ToArray());
        var result = group.ResolveHookedStirrupGeometry(ReinforcementCatalog.Read(input));
        if (!supported)
        {
            Assert.Null(result);
            return;
        }

        var geometry = Assert.IsType<ModelReinforcementBarGeometry>(result);
        var placement = Assert.IsType<ModelReinforcementGroupPlacement>(geometry.Placement);
        Assert.Equal(7, geometry.Path.Arcs.Count);
        Assert.Equal(320, placement.GetOffset(2).X, 8);
        Assert.Equal(-240, placement.GetOffset(2).Y, 8);
        Assert.Equal(440, placement.LastOffset.X, 8);
        Assert.Equal(-330, placement.LastOffset.Y, 8);

        static ModelVector3D Transform(ModelVector3D p) => new(
            42 + 0.8 * p.X + 0.6 * p.Y, -109 - 0.6 * p.X + 0.8 * p.Y, 18 + p.Z);
        static ReinforcementSubtype9Element TransformElement(ReinforcementSubtype9Element element) =>
            element with { Points = element.Points!.Select(p => p with { Position = Transform(p.Position) }).ToArray() };
    }

    [Fact]
    public void RejectsAConflictingModifierOrABreakInTheStoredContour()
    {
        using var input = new MemoryStream("TEST GRADE SIZE U 8 10"u8.ToArray());
        var catalog = ReinforcementCatalog.Read(input);
        var group = CreateGroup();
        var source = group.Source!;
        source.RebarModifiers[0].ModelLine = [new(0, 0, 2), new(1000, 0, 2)];
        Assert.Null(group.ResolveHookedStirrupGeometry(catalog));

        group = CreateGroup(withNotch: true);
        Assert.Null(group.ResolveHookedStirrupGeometry(catalog));
    }

    private static ModelGeneratedReinforcementGroup CreateGroup(bool withNotch = false, bool paired = false)
    {
        double hookZ = paired ? 240 : 0;
        var modifier = new ModelRebarModifier(default(ObjectRow) with { Id = 42, Type = 96, Subtype = 1 },
            0, null, null)
        {
            HasSupportedHookLayout = true,
            StoredEndDetailHookSettings = new(135, 20, 60, null),
            ModelLine = [new(0, 0, hookZ), new(1000, 0, hookZ)],
        };
        var lowStart = new ModelVector3D(0, 0, 0);
        var lowEnd = new ModelVector3D(1000, 0, 0);
        var upperNear = new ModelVector3D(0, 0, 240);
        GeometryListPoint[] farFace =
        [
            new(new(0, 300, 0), 0), new(new(1000, 300, 0), 0),
            new(new(1000, 300, 240), 0), new(new(0, 300, 240), 0),
        ];
        if (withNotch)
            farFace = [..farFace[..3], new(new(600, 300, 240), 0), new(new(600, 300, 235), 0),
                new(new(570, 300, 235), 0), new(new(570, 300, 240), 0), farFace[^1]];
        var source = new ModelReinforcement(default, 0, null, null, null)
        {
            ModifierIds = [42],
            RebarModifiers = [modifier],
            StoredSubtype9Definition = new(new(9, null, "GRADE", "SIZE", null, 20),
                [Face(20, lowStart, new(0, 300, 0)), Face(21, lowStart, upperNear),
                    Face(22, upperNear, new(0, 300, 240)),
                    new(23, 0, farFace) { LegFacePlacement = new(1, 0, false) }],
                [new ReinforcementSubtype9Element(24, 0, [new(lowStart, 0), new(lowEnd, 0)])
                {
                    StoredSettings = new(25, 26, 27, 1, 1, [0, 0, 200]),
                }])
            {
                StoredFrame = new(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)),
            },
        };

        return new(default, 0, null, null)
        {
            Source = source,
            Members = [new(1, null, null), new(2, null, null), new(3, null, null), new(4, null, null)],
            StoredBounds = new(new(100, 20, paired ? 20 : 15), new(paired ? 650 : 700, 280, 220)),
        };

        static ReinforcementSubtype9Element Face(int id, ModelVector3D a, ModelVector3D b) =>
            new(id, 0, [new(a, 0), new(a with { X = 1000 }, 0), new(b with { X = 1000 }, 0), new(b, 0)])
            {
                LegFacePlacement = new(1, 0, false),
            };
    }
}
