using IOScene;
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
    }
}
