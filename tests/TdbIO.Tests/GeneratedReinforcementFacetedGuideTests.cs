using System.Text;
using Xunit;

namespace TdbIO.Tests;

public sealed class GeneratedReinforcementFacetedGuideTests
{
    [Theory]
    [InlineData(1, -30, false)]
    [InlineData(2, 0, false)]
    [InlineData(2, 0, true)]
    public void ReconstructsPathsInStationOrder(int layer, double capOffset, bool straight)
    {
        var (group, expected) = CreateGroup(layer, capOffset, straight);
        var catalog = Catalog();
        var geometry = Assert.IsType<ModelGeneratedReinforcementPaths>(group.ResolveFacetedGuideBarGeometry(catalog));

        Assert.Equal(4, geometry.ActualDiameter);
        Assert.Equal(expected.Length, geometry.Paths.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            var path = geometry.Paths[i];
            var corners = expected[i];
            Assert.Equal(straight ? 0 : 2, path.Arcs.Count);
            AssertPoint(corners[0], path.Vertices[0]);
            AssertPoint(corners[^1], path.Vertices[^1]);
            if (straight) continue;

            Assert.Equal(8, path.Arcs[0].Radius);
            Assert.Equal(8, path.Arcs[1].Radius);
            Assert.Equal(Math.PI / 2, path.Arcs[0].SweepRadians, 10);
            Assert.Equal(Math.PI / 2, path.Arcs[1].SweepRadians, 10);
            Assert.Equal(corners[1].Y, path.Vertices[2].Y, 7);
            Assert.Equal(corners[2].Y, path.Vertices[3].Y, 7);
        }
    }

    [Fact]
    public void RequiresMatchingBoundsAndSupportedSideLayers()
    {
        var catalog = Catalog();
        var (unmatched, _) = CreateGroup(1, 0, false);
        var bounds = unmatched.StoredBounds!.Value;
        unmatched.StoredBounds = bounds with { Max = bounds.Max with { X = bounds.Max.X + 1 } };
        Assert.Null(unmatched.ResolveFacetedGuideBarGeometry(catalog));
        Assert.Null(CreateGroup(1, 0, true).Group.ResolveFacetedGuideBarGeometry(catalog));
        Assert.Null(CreateGroup(3, 0, false).Group.ResolveFacetedGuideBarGeometry(catalog));
    }

    private static (ModelGeneratedReinforcementGroup Group, ModelVector3D[][] Paths) CreateGroup(int layer,
        double offset, bool straight)
    {
        const double guideRadius = 160, inset = 10, pitch = 60, tip = 80;
        var outerStart = new ModelVector3D(200, 0, 0);
        var outerEnd = new ModelVector3D(0, 0, 200);
        var innerStart = new ModelVector3D(120, 0, 0);
        var innerEnd = new ModelVector3D(0, 0, 120);
        var source = new ModelReinforcement(default, 0, null, null, null)
        {
            StoredSubtype9Definition = new(new(1, null, "Steel", "4", null, 6),
                [
                    Side(2, outerStart, outerEnd, layer),
                    Face(3, [outerStart, innerStart, innerEnd, outerEnd], 1, offset),
                    Side(4, innerEnd, innerStart, layer),
                ],
                [new ReinforcementSubtype9Element(5, 0,
                    [new(new(guideRadius, 0, 0), 0), new(new(guideRadius / Math.Sqrt(2), 0, guideRadius / Math.Sqrt(2)), 40),
                        new(new(0, 0, guideRadius), 0)])
                {
                    StoredSettings = new(6, 7, 8, 1, 1, [inset, 0, pitch]),
                }])
            {
                StoredFrame = new(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)),
            },
        };

        var paths = new ModelVector3D[straight ? 1 : 4][];
        for (int i = 0; i < paths.Length; i++)
        {
            double angle = (straight ? inset : inset + (i + 1) * pitch) / guideRadius;
            double x = Math.Cos(angle), z = Math.Sin(angle);
            double cover = straight ? 0 : (inset + (layer - 1) * 4) * Math.Sqrt(2);
            double outer = (200 - cover) / (x + z), inner = (120 + cover) / (x + z);
            double bridge = inset + offset;
            paths[i] = straight
                ? [new(x * outer, bridge, z * outer), new(x * inner, bridge, z * inner)]
                : [new(x * outer, tip, z * outer), new(x * outer, bridge, z * outer),
                    new(x * inner, bridge, z * inner), new(x * inner, tip, z * inner)];
        }
        var corners = paths.SelectMany(path => path).ToArray();
        return (new(default, 0, null, null)
        {
            Source = source,
            Members = paths.Select((_, i) => new ModelGeneratedReinforcementMember(i + 10, null, null)).ToArray(),
            StoredBounds = new(new(corners.Min(p => p.X), corners.Min(p => p.Y), corners.Min(p => p.Z)),
                new(corners.Max(p => p.X), corners.Max(p => p.Y), corners.Max(p => p.Z))),
        }, paths);

        static ReinforcementSubtype9Element Side(int id, ModelVector3D a, ModelVector3D b, int layer) =>
            Face(id, [a, b, b with { Y = tip }, a with { Y = tip }], layer, 0);

        static ReinforcementSubtype9Element Face(int id, ModelVector3D[] points, int layer, double offset) =>
            new(id, 0, points.Select(point => new GeometryListPoint(point, 0)).ToArray())
            {
                LegFacePlacement = new(layer, offset, false),
            };
    }

    private static void AssertPoint(ModelVector3D expected, ModelVector3D actual)
    {
        Assert.Equal(expected.X, actual.X, 7);
        Assert.Equal(expected.Y, actual.Y, 7);
        Assert.Equal(expected.Z, actual.Z, 7);
    }

    private static ReinforcementCatalog Catalog()
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes("Series Steel 4 main 4 4"));
        return ReinforcementCatalog.Read(stream);
    }
}
