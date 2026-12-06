using System.Globalization;
using IOScene;

namespace TdbIO.Scene;

public static partial class TdbSceneReader
{
    private static void AddGridAxes(SceneDocument scene, IReadOnlyList<GridPlaneGeometry>? planes)
    {
        if (planes is null || planes.Count == 0) return;

        foreach (var group in planes.GroupBy(plane => plane.GridId))
        {
            var system = new SceneGridSystem { ModelId = ModelId };
            if (group.Key is int id) system.Name = "Grid " + id.ToString(CultureInfo.InvariantCulture);
            foreach (var plane in group)
            {
                if (plane.GetPlanAxis() is not { } axis) continue;

                Vector3d start = ToMetres(axis.Start);
                Vector3d end = ToMetres(axis.End);
                system.Lines.Add(new SceneGridLine { Name = plane.Label, Start = start, End = end, Elevation = start.Z });
            }
            if (system.Lines.Count > 0) scene.Grids.Add(system);
        }
    }
}
