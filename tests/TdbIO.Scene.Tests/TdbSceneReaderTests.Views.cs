using IOScene;
using TdbIO.Tests;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed partial class TdbSceneReaderTests
{
    [Theory]
    [InlineData(ModelViewProjection.Unknown, SceneProjection.Orthographic)]
    [InlineData(ModelViewProjection.Orthographic, SceneProjection.Orthographic)]
    [InlineData(ModelViewProjection.Perspective, SceneProjection.Perspective)]
    public void ModelViewUsesSavedProjectionAndAppliesDepth(ModelViewProjection projection, SceneProjection expectedProjection)
    {
        var model = SinglePartModel("IPE200", new(1, 0, 0, 0), new(2, 6000, 0, 0));
        var view = new ModelViewRow(27, "Section", 2000, 500, new(1, 0, 0), new(0, 0, 1),
            new(1, 0, 0), new(0, 1, 1), new(0, 0, 0), new(10000, 6000, 8000))
        {
            ViewOrigin = new(0, 3000, 0),
            Projection = projection,
        };
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ModelViews = [view, view with { Name = "" }] });
        var viewpoint = Assert.Single(result.Document.Viewpoints);

        Assert.Equal("Section", viewpoint.Name);
        Assert.Equal(expectedProjection, viewpoint.Camera.Projection);
        Assert.Equal(new Vector3d(5, 2.25, 4), viewpoint.Camera.Target);
        Assert.Equal(new Vector3d(0, 1, 1).Normalized(), viewpoint.Camera.Up);
        Assert.True(viewpoint.Camera.Position.Y < viewpoint.Camera.Target.Y);
        Assert.True(viewpoint.Camera.Position.Z > viewpoint.Camera.Target.Z);
        Assert.Equal(new BoundingBox3d(new(0, 1, 0), new(10, 3.5, 8)), result.ViewpointBounds["27"]);
        Assert.Empty(result.ViewpointHiddenElements);
    }

    [Fact]
    public void OnlyHidesReinforcementWhenBothSavedSwitchesAreOff()
    {
        using var db1 = new MemoryStream(Synthetic.StraightReinforcementDb1(withHook: false));
        using var catalog = new MemoryStream("TEST GRADE SIZE U 16 20"u8.ToArray());
        var document = Assert.IsType<Db1Document>(TdbFile.Open(db1));
        var hidden = new ModelViewRow(27, "Section", 2000, 500, new(1, 0, 0), new(0, 0, 1),
            new(1, 0, 0), new(0, 1, 1), new(0, 0, 0), new(10000, 6000, 8000))
        {
            Visibility = new(ModelViewObjectTypes.Parts, ModelViewObjectTypes.Parts),
        };
        var shown = hidden with
        {
            Id = 28,
            Name = "Both on",
            Visibility = new(ModelViewObjectTypes.Reinforcement, ModelViewObjectTypes.Reinforcement),
        };
        var mixed = hidden with
        {
            Id = 29,
            Name = "Components on",
            Visibility = new(ModelViewObjectTypes.Parts, ModelViewObjectTypes.Reinforcement),
        };
        var result = TdbSceneReader.Read(document.ReadModel(), new TdbSceneOptions
        {
            ReinforcementCatalog = ReinforcementCatalog.Read(catalog),
            ModelViews = [hidden, shown, mixed],
        });

        var bar = Assert.Single(result.Document.Elements, element => element.Category == "Reinforcement");
        Assert.Equal([bar.Id], result.ViewpointHiddenElements["27"]);
        Assert.Empty(result.ViewpointHiddenElements["28"]);
        Assert.Empty(result.ViewpointHiddenElements["29"]);
    }
}
