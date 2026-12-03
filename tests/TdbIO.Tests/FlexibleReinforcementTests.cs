using System.Text.Json;
using TdbIO.Internal;
using TdbIO.Scene;
using Xunit;

namespace TdbIO.Tests;

public sealed class FlexibleReinforcementTests
{
    [Theory]
    [InlineData(425, 4, -162.5, -475)]
    [InlineData(410, 3, -255, -460)]
    [InlineData(19, 1, -50, -50)]
    public void CentresTheInteriorBetweenTheStoredPlacementPlanes(double span, int count, double interior, double last)
    {
        var group = Group(span);
        var placement = Assert.IsType<ModelReinforcementGroupPlacement>(group.GroupPlacement);
        Assert.Equal(count, placement.BarCount);
        Assert.Equal(new ModelVector3D(0, 0, -50), placement.GetOffset(0));
        if (count > 2) Assert.Equal(new ModelVector3D(0, 0, interior), placement.GetOffset(1));
        Assert.Equal(new ModelVector3D(0, 0, last), placement.GetOffset(count - 1));
    }

    [Fact]
    public void ExposesNonuniformStationsToJsonAndUsesThemForTheScene()
    {
        var group = Group(425);
        using var input = new MemoryStream(Synthetic.Gzip(Synthetic.Db1TablesPayload(Synthetic.Db1Section(null, 4, [1]))));
        var model = new TeklaModel(Assert.IsType<Db1Document>(TdbFile.Open(input)), Guid.Empty, [], [], [], [], [group])
        {
            Reinforcements = [group],
        };
        using var json = JsonDocument.Parse(model.ToJson());
        var placement = json.RootElement.GetProperty("reinforcements")[0].GetProperty("groupPlacement");
        Assert.Equal(-50, placement.GetProperty("firstOffset").GetProperty("z").GetDouble());
        Assert.Equal(-162.5, placement.GetProperty("firstInteriorOffset").GetProperty("z").GetDouble());
        Assert.Equal(-200, placement.GetProperty("interiorStep").GetProperty("z").GetDouble());
        using var catalogInput = new MemoryStream("TEST A 8 U 8 10"u8.ToArray());
        var scene = TdbSceneReader.Read(model, new TdbSceneOptions
        {
            ModelKey = "flexible",
            ReinforcementCatalog = ReinforcementCatalog.Read(catalogInput),
        });
        Assert.Equal(1, scene.BentReinforcementGroupCount);
        Assert.Single(scene.Document.Geometries);
        Assert.Equal(4, scene.Document.Instances.Count);
    }

    private static ModelReinforcement Group(double span)
    {
        var group = new ModelReinforcement(default(ObjectRow) with { Id = 1, Type = 47, Subtype = 1 }, 0, null, null, null)
        {
            Grade = "A",
            Size = "8",
            BendRadii = [16],
            Hooks = [default, default],
            ReferencePath = [new(0, 100, 60), new(0, 0, 60), new(100, 0, 60), new(100, 100, 60)],
            Distribution = new(6, [200], [new(0, 0, -30), new(0, 0, -30 - span), default, default]),
        };
        group.GroupPlacementCandidate = ReinforcementFlexibleSpacing.Resolve(group,
            new(new(0, 0, 40), new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)));
        return group;
    }

    [Theory]
    [InlineData(1, 30, 14, -30, -270, -3810)]
    [InlineData(4, 0, 12, -270, -570, -3570)]
    public void AppliesStirrupCoversAndSeparatesTheHooks(int family, double cover, int count,
        double firstOffset, double nextOffset, double lastOffset)
    {
        var offsets = new List<ModelVector3D> { default, new(0, 0, -3840) };
        for (int i = 0; i < (family == 1 ? 5 : 4); i++)
            offsets.Add(new(30, 30, cover));
        offsets.Add(new(25, 25, cover));
        var group = new ModelReinforcement(default(ObjectRow) with { Id = 1, Type = 47, Subtype = 1 }, 0, null, null, null)
        {
            Grade = "A",
            Size = "8",
            BendRadii = [16],
            Hooks = [new(90, 16, 40), new(90, 16, 40)],
            ReferencePath = [default, new(0, -600, 0), new(600, -600, 0), new(600, 0, 0), default],
            Distribution = new(6, [300], offsets),
        };
        var frame = new ModelReinforcementFrame(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));
        group.CoveredStirrup = Assert.IsType<ReinforcementCoveredStirrup>(ReinforcementCoveredStirrup.Read(group, frame, family));
        group.GroupPlacementCandidate = ReinforcementFlexibleSpacing.Resolve(group, frame);
        var placement = Assert.IsType<ModelReinforcementGroupPlacement>(group.GroupPlacement);
        Assert.Equal(count, placement.BarCount);
        Assert.Equal(firstOffset, placement.GetOffset(0).Z);
        Assert.Equal(nextOffset, placement.GetOffset(1).Z);
        Assert.Equal(lastOffset, placement.LastOffset.Z);
        var path = Assert.IsType<ModelReinforcementPath>(group.GetBentPath(10));
        Assert.Equal(5, path.Arcs.Count);
        Assert.Equal(new ModelVector3D(91, -30, 0), path.Vertices[0]);
        Assert.Equal(new ModelVector3D(30, -91, -11), path.Vertices[^1]);
        Assert.Null(group.GetBentPath(12));
    }
}
