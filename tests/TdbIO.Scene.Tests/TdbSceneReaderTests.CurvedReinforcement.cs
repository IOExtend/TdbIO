using IOScene;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed partial class TdbSceneReaderTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(-1, 20)]
    public void DrawsAContinuousCircularBarWithTangentEndCaps(int direction, int scale)
    {
        var (model, group) = CreateCurvedLegFaceModel(direction, scale);
        using var input = new MemoryStream("TEST GRADE SIZE U 2 2"u8.ToArray());
        var catalog = ReinforcementCatalog.Read(input);
        var geometry = Assert.IsType<ModelGeneratedReinforcementPaths>(group.ResolveCurvedLegFaceBarGeometry(catalog));
        var nativeGroup = Assert.IsType<ModelResolvedGeneratedReinforcement.IndividualPaths>(
            Assert.Single(model.ResolveGeneratedReinforcementGeometry(catalog)));
        Assert.Same(group, nativeGroup.Group);
        Assert.Equal(geometry.Paths.Count, nativeGroup.Geometry.Paths.Count);
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ReinforcementCatalog = catalog, TransparentParts = true });

        Assert.Equal(1, result.BentReinforcementGroupCount);
        Assert.Equal(3, result.Document.Instances.Count);
        Assert.Equal(3, geometry.Paths.Count);
        for (int i = 0; i < geometry.Paths.Count; i++)
        {
            var path = geometry.Paths[i];
            Assert.Equal(path.Vertices, nativeGroup.Geometry.Paths[i].Vertices);
            Assert.Equal(path.Arcs, nativeGroup.Geometry.Paths[i].Arcs);
            var arc = Assert.Single(path.Arcs);
            double radius = (80 + 40 * i) * scale;
            double trim = Math.Asin(3 / radius);
            Assert.Equal(0, arc.StartVertexIndex);
            Assert.Equal(radius, arc.Radius, 8);
            Assert.Equal(Math.PI / 3 - 2 * trim, arc.SweepRadians, 8);
            Assert.Equal(new ModelVector3D(0, -direction, 0), arc.Normal);
            Assert.Equal(direction * 6, path.Vertices[0].Y);
            Assert.Equal(direction * 3, path.Vertices[0].Z, 8);

            var instance = result.Document.Instances[i];
            Assert.Equal(new RgbaColor(174, 199, 102), instance.Color);
            var mesh = Assert.Single(result.Document.Geometries, value => value.Id == instance.GeometryId);
            double capArea = 36 * Math.Sin(Math.Tau / 72) * 0.001 * 0.001;
            GetTangentAndCheckCap(path.Vertices[0], -1);
            GetTangentAndCheckCap(path.Vertices[^1], 1);
            var rings = mesh.Vertices.Chunk(72).SkipLast(2);
            var stations = rings.Select(ring => ring.Aggregate(Vector3d.Zero, (sum, point) => sum + point) / ring.Length).ToArray();
            for (int j = 1; j < stations.Length; j++)
            {
                var midpoint = (stations[j - 1] + stations[j]) / 2;
                double sagitta = radius / 1000 - double.Hypot(midpoint.X, midpoint.Z);
                Assert.InRange(sagitta, 0, 0.0005);
            }

            void GetTangentAndCheckCap(ModelVector3D point, int sign)
            {
                var radial = new Vector3d(point.X / radius, 0, point.Z / radius);
                var normal = new Vector3d(arc.Normal.X, arc.Normal.Y, arc.Normal.Z);
                Assert.Equal(capArea, AssertClosedAndMeasureCap(mesh, Vector3d.Cross(normal, radial) * sign), 12);
            }
        }
    }

    [Fact]
    public void RejectsCircularBarsWhenTheirSavedGroupBoundsDisagree()
    {
        var (_, group) = CreateCurvedLegFaceModel(1);
        using var input = new MemoryStream("TEST GRADE SIZE U 2 2"u8.ToArray());
        var bounds = group.StoredBounds!.Value;
        group.StoredBounds = bounds with { Max = bounds.Max with { X = bounds.Max.X + 1 } };
        Assert.Null(group.ResolveCurvedLegFaceBarGeometry(ReinforcementCatalog.Read(input)));
    }

    private static (TeklaModel Model, ModelGeneratedReinforcementGroup Group) CreateCurvedLegFaceModel(int direction, int scale = 1)
    {
        const double sweep = Math.PI / 3;
        var source = new ModelReinforcement(default(ObjectRow) with { Id = 1, Type = 47, Subtype = 9 }, 0, null, null, null)
        {
            Class = 10,
            StoredSubtype9Definition = new(new(8, null, "GRADE", "SIZE", null, 0),
                [new(9, 0, Vertices(At(60, 0), At(60, sweep / 2), At(60, sweep), At(180, sweep), At(180, sweep / 2), At(180, 0)))
                {
                    LegFacePlacement = new(2, 0, false),
                }],
                [Guide(0, 20, 20, 3), Guide(sweep / 2, 20, 20, null), Guide(sweep, 20, 20, null)])
            {
                StoredFrame = new(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)),
            },
        };
        var tips = new[] { 80d, 120d, 160d }.SelectMany(radius =>
        {
            double angle = Math.Asin(3 / (radius * scale));
            return new[] { At(radius, angle), At(radius, sweep - angle) };
        }).ToArray();
        var group = new ModelGeneratedReinforcementGroup(default(ObjectRow) with { Id = 2, Type = 10247 }, 0, null, null)
        {
            Source = source,
            Members = [new(11, null, null), new(12, null, null), new(13, null, null)],
            StoredBounds = new(new(tips.Min(p => p.X), direction * 6, tips.Min(p => p.Z)),
                new(tips.Max(p => p.X), direction * 6, tips.Max(p => p.Z))),
        };
        var doc = Db1Document.Create(TdbIO.Tests.Synthetic.Db1Payload([]));
        var model = new TeklaModel(doc, Guid.Empty, [], [], [], [], [source, group])
        {
            Reinforcements = [source],
            GeneratedReinforcementGroups = [group],
        };
        return (model, group);

        ModelVector3D At(double radius, double angle) => new(radius * scale * Math.Cos(angle), 0, direction * radius * scale * Math.Sin(angle));
        static GeometryListPoint[] Vertices(params ModelVector3D[] points) => points.Select(point => new GeometryListPoint(point, 0)).ToArray();
        ReinforcementSubtype9Element Guide(double angle, double lead, double trail, int? count) =>
            new(10, 0, Vertices(At(60, angle), At(180, angle)))
            {
                StoredSettings = new(20, 21, 22, 1, 1, [lead * scale, trail * scale]) { RequestedBarCount = count },
            };
    }
}
