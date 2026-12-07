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
        IReadOnlyDictionary<uint, LegacyReferenceObjectLabel> labels, IEnumerable<LegacyReferenceGridPlacement> placements)
    {
        var matched = new HashSet<LegacyReferenceInstance>();
        foreach (var placement in placements)
        {
            matched.Add(placement.Instance);
            string name = labels.GetValueOrDefault(placement.Instance.ObjectId).Name
                ?? string.Create(CultureInfo.InvariantCulture, $"Grid {placement.Instance.ObjectId}");
            var system = new SceneGridSystem { ModelId = scene.Models[0].Id, Name = name };
            var frame = placement.AxisPlacement;
            var transform = new Transform3d(ToSceneVector(frame.AxisX), ToSceneVector(frame.AxisY),
                ToSceneVector(frame.AxisZ), ToSceneVector(frame.Origin));
            for (int index = 0; index < placement.Axes.Count; index++)
            {
                var axis = placement.Axes[index];
                var (start, end) = placement.PlacedSegments is { } segments
                    ? (ToSceneVector(segments[index].Start), ToSceneVector(segments[index].End))
                    : (transform.Apply(ToMetres(axis.Start)), transform.Apply(ToMetres(axis.End)));
                system.Lines.Add(GridLine(axis.Label ?? string.Empty, start, end));
            }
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
