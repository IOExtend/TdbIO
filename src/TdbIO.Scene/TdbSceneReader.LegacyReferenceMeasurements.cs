using IOScene;

namespace TdbIO.Scene;

public static partial class TdbSceneReader
{
    private static readonly Dictionary<TrimBimPropertyKind, TrimBimPropertyUnit> LegacyCalculatedGeometryUnits = new()
    {
        [TrimBimPropertyKind.Volume] = new(TrimBimPropertyKind.Volume, "CUBIC_METRE", 1, 1),
        [TrimBimPropertyKind.Area] = new(TrimBimPropertyKind.Area, "SQUARE_METRE", 1, 1),
        [TrimBimPropertyKind.Length] = new(TrimBimPropertyKind.Length, "MILLIMETRE", 1, 0.001),
    };

    private static void AddLegacyCalculatedGeometry(SceneDocument scene, Dictionary<uint, int> objectIndices,
        IReadOnlyDictionary<uint, LegacyReferenceGeometryValues> geometry)
    {
        foreach (var (objectId, measurements) in geometry)
        {
            if (!objectIndices.TryGetValue(objectId, out int index)) continue;
            var center = measurements.CenterOfGravity;
            TrimBimProperty[] properties =
            [
                new("Volume", TrimBimPropertyKind.Volume, measurements.Volume),
                new("Area", TrimBimPropertyKind.Area, measurements.Area),
                new("CenterOfGravityX", TrimBimPropertyKind.Length, center.X),
                new("CenterOfGravityY", TrimBimPropertyKind.Length, center.Y),
                new("CenterOfGravityZ", TrimBimPropertyKind.Length, center.Z),
                new("IsSolid", TrimBimPropertyKind.Boolean, measurements.IsSolid),
            ];
            if (TrimBimSceneReader.AddSavedPropertySet(scene, "CalculatedGeometryValues", properties,
                LegacyCalculatedGeometryUnits) is int setId)
                scene.Elements[index + 1].PropertySetIds.Add(setId);
        }
    }
}
