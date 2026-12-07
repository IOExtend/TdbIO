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
                system.Lines.Add(GridLine(plane.Label, start, end));
            }
            if (system.Lines.Count > 0) scene.Grids.Add(system);
        }
    }

    private static HashSet<LegacyReferenceInstance> AddLegacyGridAxes(SceneDocument scene,
        LegacyReferenceAttributesDocument attributes, IReadOnlyList<LegacyReferenceInstance> instances,
        IReadOnlyList<LegacyReferenceCurveSet> definitions)
    {
        var matched = new HashSet<LegacyReferenceInstance>();
        foreach (var (instance, axes) in attributes.ResolveGridPlacements(instances, definitions))
        {
            matched.Add(instance);
            string name = attributes.Labels.GetValueOrDefault(instance.ObjectId).Name
                ?? string.Create(CultureInfo.InvariantCulture, $"Grid {instance.ObjectId}");
            var system = new SceneGridSystem { ModelId = scene.Models[0].Id, Name = name };
            var transform = new Transform3d(ToSceneVector(instance.AxisX), ToSceneVector(instance.AxisY),
                ToSceneVector(instance.AxisZ), ToSceneVector(instance.Origin));
            foreach (var axis in axes)
                system.Lines.Add(GridLine(axis.Label ?? string.Empty, transform.Apply(ToMetres(axis.Start)), transform.Apply(ToMetres(axis.End))));
            scene.Grids.Add(system);
        }
        return matched;
    }

    private static void AddPlacedReferenceGridAxes(SceneDocument scene, IReadOnlyList<SceneGridSystem> grids,
        int modelId, Transform3d transform)
    {
        foreach (var grid in grids)
        {
            var placed = new SceneGridSystem { ModelId = modelId, Name = grid.Name };
            foreach (var line in grid.Lines)
                placed.Lines.Add(GridLine(line.Name, transform.Apply(line.Start), transform.Apply(line.End)));
            scene.Grids.Add(placed);
        }
    }

    private static SceneGridLine GridLine(string name, Vector3d start, Vector3d end) =>
        new() { Name = name, Start = start, End = end, Elevation = start.Z };
}
