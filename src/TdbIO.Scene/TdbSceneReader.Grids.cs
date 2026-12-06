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
        IReadOnlyList<LegacyReferenceGridAxis> axes, IReadOnlyList<LegacyReferenceInstance> instances,
        IReadOnlyList<LegacyReferenceCurveSet> definitions, IReadOnlyDictionary<uint, LegacyReferenceObjectLabel> labels)
    {
        var curvesById = definitions.ToDictionary(curve => curve.Id);
        var axesByObject = axes.ToLookup(axis => axis.ObjectId);
        var matched = new HashSet<LegacyReferenceInstance>();
        foreach (var instance in instances)
        {
            if (!axesByObject.Contains(instance.ObjectId) || !curvesById.TryGetValue(instance.DefinitionId, out var definition))
                continue;
            var objectAxes = axesByObject[instance.ObjectId].ToArray();
            if (!MatchesGridDefinition(objectAxes, definition) || !matched.Add(instance)) continue;
            string name = labels.GetValueOrDefault(instance.ObjectId).Name
                ?? string.Create(CultureInfo.InvariantCulture, $"Grid {instance.ObjectId}");
            var system = new SceneGridSystem { ModelId = scene.Models[0].Id, Name = name };
            var transform = new Transform3d(ToSceneVector(instance.AxisX), ToSceneVector(instance.AxisY),
                ToSceneVector(instance.AxisZ), ToSceneVector(instance.Origin));
            foreach (var axis in objectAxes)
                system.Lines.Add(GridLine(axis.Label ?? string.Empty, transform.Apply(ToMetres(axis.Start)), transform.Apply(ToMetres(axis.End))));
            scene.Grids.Add(system);
        }
        return matched;
    }

    private static bool MatchesGridDefinition(LegacyReferenceGridAxis[] axes, LegacyReferenceCurveSet definition)
    {
        // Replace only complete line definitions; circular arcs, points and unmatched curves keep their original rendering.
        if (definition.EnvelopeRadius != null || definition.Arcs.Count != 0 || definition.Segments.Count != axes.Length)
            return false;
        var segments = new HashSet<(Vector3d Start, Vector3d End)>();
        foreach (var segment in definition.Segments)
        {
            var start = GridMatchPoint(ToSceneVector(segment.Start));
            var end = GridMatchPoint(ToSceneVector(segment.End));
            if (start == end || segments.Contains((end, start)) || !segments.Add((start, end))) return false;
        }
        foreach (var axis in axes)
        {
            var start = GridMatchPoint(ToMetres(axis.Start));
            var end = GridMatchPoint(ToMetres(axis.End));
            if (!segments.Remove((start, end)) && !segments.Remove((end, start))) return false;
        }
        return true;
    }

    private static Vector3d GridMatchPoint(Vector3d point) =>
        new(Math.Round(point.X, 9), Math.Round(point.Y, 9), Math.Round(point.Z, 9));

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
