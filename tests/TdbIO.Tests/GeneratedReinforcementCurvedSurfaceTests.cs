using System.Text;
using Xunit;

namespace TdbIO.Tests;

public sealed class GeneratedReinforcementCurvedSurfaceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolvesBothSidesOfTheChordGuideAndUsesSavedGroupBounds(bool exchange)
    {
        var (outer, inner, outerPositions, innerPositions) = CreateGroups(exchange);
        var catalog = Catalog();
        Verify(outer, outerPositions);
        Verify(inner, innerPositions);

        void Verify(ModelGeneratedReinforcementGroup group, IReadOnlyList<ModelVector3D> positions)
        {
            Assert.Null(group.ResolveLegSurfaceBarGeometry(catalog));
            var geometry = Assert.IsType<ModelGeneratedReinforcementGeometry>(group.ResolveCurvedLegSurfaceBarGeometry(catalog));
            Assert.Equal(4, geometry.ActualDiameter);
            Assert.Equal(positions.Count, geometry.CutAxes.Count);
            for (int i = 0; i < positions.Count; i++)
            {
                var axis = geometry.CutAxes[i];
                Assert.Equal(positions[i].X, axis.Start.X, 7);
                Assert.Equal(positions[i].Y, axis.Start.Y, 7);
                Assert.Equal(2, axis.Start.Z);
                Assert.Equal(axis.Start with { Z = 18 }, axis.End);
            }
        }
    }

    [Fact]
    public void LeavesBothGroupsUnresolvedWhenTheirBoundsCannotBeReconciled()
    {
        var (outer, inner, _, _) = CreateGroups(exchange: true);
        var catalog = Catalog();
        var bounds = outer.StoredBounds!.Value;
        outer.StoredBounds = bounds with { Max = bounds.Max with { Y = bounds.Max.Y - 2 } };

        Assert.Null(outer.ResolveCurvedLegSurfaceBarGeometry(catalog));
        Assert.Null(inner.ResolveCurvedLegSurfaceBarGeometry(catalog));
    }

    private static (ModelGeneratedReinforcementGroup Outer, ModelGeneratedReinforcementGroup Inner,
        ModelVector3D[] OuterPositions, ModelVector3D[] InnerPositions) CreateGroups(bool exchange)
    {
        var curved = new ModelPart(1, Guid.Empty, 2, 2, 0, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, 100, 0, 0), new(2, 0, 100, 0), 100 * Math.PI / 2, null)
        {
            LocalFrame = new(default, new(1, new(1, 0, 0), new(0, 1, 0))),
            RectangularSection = new(20, 20),
            PolybeamRectangularPlacement = new(10, 0),
            PolybeamPath = new([new(100, 0, 0), new(0, 100, 0)], new(0, default, new(0, 0, 1), 100, Math.PI / 2)),
        };
        var straight = new ModelPart(2, Guid.Empty, 2, 0, 0, null, null, "", "", "", "", 1, 0, 0, "",
            new(3, 100, -100, 10), new(4, 100, 0, 10), 100, null)
        {
            LocalFrame = new(default, new(2, new(0, 1, 0), new(0, 0, 1))),
            RectangularSection = new(20, 20),
            RectangularSectionPlacement = default(ModelRectangularSectionPlacement),
        };
        var source = new ModelReinforcement(default, 0, null, null, null)
        {
            LegSurfaceIds = [11, 12, 13],
            LegSurfaces = [CurvedSurface(curved, false), CurvedSurface(curved, true), new(default, 0, null, null)
            {
                ParentPart = straight,
                StoredPick = new(new(-20, 10, 110), new(0, 0, 1)),
            }],
            StoredSubtype9Definition = new(new(10, null, "Steel", "4", null, 0), [],
                [new ReinforcementSubtype9Element(11, 12,
                    [new(new(110, -100, 20), 0), new(new(110, 0, 20), 0), new(new(0, 110, 20), 0)])
                {
                    StoredSettings = new(20, 21, 22, 1, 1, [3, 0, 40]),
                }])
            {
                StoredFrame = new(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)),
            },
        };
        ModelVector3D[] outerPositions =
        [
            new(103.15583771846774, 19.03043464201622, 0),
            new(89.64312840387909, 54.630075228893425, 0),
            new(64.3412107419276, 83.15435510413019, 0),
            new(30.485500018138858, 100.87728354601444, 0),
            new(-0.5852709660483744, 107.05764415879031, 0),
        ];
        ModelVector3D[] innerPositions =
        [
            new(89.80175407577426, 16.374142250462093, 0),
            new(78.32208294071604, 47.06559449149468, 0),
            new(56.77673000452884, 71.83330964096712, 0),
            new(27.829207626584726, 87.52319990332094, 0),
        ];
        if (exchange)
            (outerPositions[0], innerPositions[0]) = (innerPositions[0], outerPositions[0]);
        var outer = Group(source, outerPositions);
        var inner = Group(source, innerPositions);
        source.GeneratedGroups = [Group(source, [new(107, -60, 0), new(107, -20, 0)]), outer, inner];
        return (outer, inner, outerPositions, innerPositions);
    }

    private static ModelRebarLegSurface CurvedSurface(ModelPart parent, bool inner)
    {
        const double middle = 3 * Math.PI / 16;
        double apothem = (inner ? 90 : 110) * Math.Cos(Math.PI / 16);
        var normal = new ModelVector3D(Math.Cos(middle), Math.Sin(middle), 0);
        return new(default, 0, null, null)
        {
            ParentPart = parent,
            StoredPick = new(new(apothem * normal.X, apothem * normal.Y, 8),
                inner ? new(-normal.X, -normal.Y, 0) : normal),
        };
    }

    private static ModelGeneratedReinforcementGroup Group(ModelReinforcement source, ModelVector3D[] positions) =>
        new(default, 0, null, null)
        {
            Source = source,
            Members = positions.Select((_, i) => new ModelGeneratedReinforcementMember(i + 30, null, null)).ToArray(),
            StoredBounds = new(new(positions.Min(p => p.X), positions.Min(p => p.Y), 2),
                new(positions.Max(p => p.X), positions.Max(p => p.Y), 18)),
        };

    private static ReinforcementCatalog Catalog()
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes("Series Steel 4 main 4 4"));
        return ReinforcementCatalog.Read(stream);
    }
}
