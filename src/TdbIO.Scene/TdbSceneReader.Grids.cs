using IOScene;

namespace TdbIO.Scene;

public static partial class TdbSceneReader
{
    private static void AddGridAxes(SceneDocument scene, IReadOnlyList<GridPlaneGeometry>? planes)
    {
        if (planes is null || planes.Count == 0) return;

        var system = new SceneGridSystem { ModelId = ModelId };
        foreach (var plane in planes)
        {
            if (plane.GetPlanAxis() is not { } axis) continue;

            Vector3d start = ToMetres(axis.Start);
            Vector3d end = ToMetres(axis.End);
            system.Lines.Add(new SceneGridLine { Name = plane.Label, Start = start, End = end, Elevation = start.Z });
        }
        if (system.Lines.Count > 0) scene.Grids.Add(system);
    }
}
