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

    [Theory]
    [InlineData(ModelViewDisplayOrientation.ViewPlane, 0, 1, 0)]
    [InlineData(ModelViewDisplayOrientation.ThreeDimensional, 0, 0, 1)]
    public void UsesTheAxesOfTheSavedDisplayOrientation(ModelViewDisplayOrientation orientation, double x, double y, double z)
    {
        var model = SinglePartModel("IPE200", new(1, 0, 0, 0), new(2, 6000, 0, 0));
        var view = new ModelViewRow(27, "Section", 2000, 500, new(1, 0, 0), new(0, 1, 0),
            new(0, 1, 0), new(0, 0, 1), new(0, 0, 0), new(10000, 6000, 8000))
        {
            DisplayOrientation = orientation,
        };

        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ModelViews = [view] });
        var camera = Assert.Single(result.Document.Viewpoints).Camera;
        Assert.Equal(new Vector3d(x, y, z), camera.Up);
        var direction = (camera.Position - camera.Target).Normalized();
        Assert.Equal(orientation == ModelViewDisplayOrientation.ViewPlane ? Vector3d.UnitZ : Vector3d.UnitX, direction);
    }

    [Fact]
    public void ConvertsLabeledVerticalGridPlanesToGridLinesInMetres()
    {
        var model = SinglePartModel("IPE200", new(1, 0, 0, 0), new(2, 6000, 0, 0));
        var vertical = new GridPlaneGeometry(12, "A2", new(12, 13, 1600, -800, 9200, 5000),
            new(13, new(0.6, 0.8, 0), new(0, 0, 1))) { Extensions = new(500, 250, 800, 400) };
        var horizontal = vertical with { Label = "Level", Axes = vertical.Axes with { SecondDirection = new(0, 1, 0) } };
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { GridPlanes = [vertical, horizontal] });

        var grid = Assert.Single(result.Document.Grids);
        var axis = Assert.Single(grid.Lines);
        Assert.Equal(result.Document.Models[0].Id, grid.ModelId);
        Assert.Equal("A2", axis.Name);
        Assert.Equal(new Vector3d(1.6, -0.8, 10), axis.Start);
        Assert.Equal(4.6, axis.End.X, 12);
        Assert.Equal(3.2, axis.End.Y, 12);
        Assert.Equal(10, axis.End.Z);
        Assert.Equal(10, axis.Elevation);
        Assert.Empty(TdbSceneReader.Read(model).Document.Grids);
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
