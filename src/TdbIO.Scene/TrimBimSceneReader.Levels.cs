using IOScene;

namespace TdbIO.Scene;

public static partial class TrimBimSceneReader
{
    private static void AddLevels(SceneDocument scene, IReadOnlyList<TrimBimObjectPlacement> placements,
        int[] parents, int[] spatialParents, double metresPerUnit)
    {
        var levels = new int[placements.Count];
        for (int i = 0; i < placements.Count; i++)
        {
            var element = scene.Elements[i + 1];
            if (element.Category != "IFCBUILDINGSTOREY") continue;
            int id = scene.Levels.Count + 1;
            scene.Levels.Add(new SceneLevel
            {
                Id = id, ModelId = element.ModelId, Name = element.Name,
                Elevation = ReadLevelElevation(placements[i], metresPerUnit),
            });
            element.Kind = SceneNodeKind.Level;
            levels[i] = id;
        }
        if (scene.Levels.Count == 0) return;

        var path = new List<int>();
        for (int i = 0; i < levels.Length; i++)
        {
            int current = i;
            while (current >= 0 && levels[current] == 0)
            {
                levels[current] = NoParent;
                path.Add(current);
                // The spatial containment can point to a different storey than the decomposition tree.
                current = spatialParents[current] == NoParent ? parents[current] : spatialParents[current];
            }
            int level = current < 0 ? NoParent : levels[current];
            foreach (int child in path) levels[child] = level;
            path.Clear();
            if (level > 0) scene.Elements[i + 1].LevelId = level;
        }
    }

    private static double? ReadLevelElevation(TrimBimObjectPlacement placement, double metresPerUnit)
    {
        // A missing IFC placement is saved with the same coordinates and axes as an explicit identity placement.
        if (placement.Origin == default && placement.AxisX == new ModelVector3D(1, 0, 0) &&
            placement.AxisY == new ModelVector3D(0, 1, 0))
            return null;
        double elevation = placement.Origin.Z * metresPerUnit;
        return double.IsFinite(elevation) ? elevation : null;
    }
}
