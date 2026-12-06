using IOScene;

namespace TdbIO.Scene;

public static partial class TdbSceneReader
{
    private static readonly Dictionary<TrimBimPropertyKind, TrimBimPropertyUnit> LegacyGeometryPropertyUnits = new()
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
                LegacyGeometryPropertyUnits) is int setId)
                scene.Elements[index + 1].PropertySetIds.Add(setId);
        }
    }

    private static void AddLegacyCircularHollowExtrusions(SceneDocument scene, Dictionary<uint, int> objectIndices,
        IReadOnlyDictionary<uint, LegacyReferenceCircularHollowExtrusion> extrusions)
    {
        foreach (var (objectId, extrusion) in extrusions)
        {
            if (!objectIndices.TryGetValue(objectId, out int index)) continue;
            var circular = new LegacyReferenceCircularExtrusion(
                extrusion.Origin, extrusion.AxisX, extrusion.Displacement, extrusion.Radius, extrusion.ProfileName);
            AddLegacyCircularExtrusion(scene, scene.Elements[index + 1], circular, extrusion.WallThickness);
        }
    }

    private static void AddLegacyCircularExtrusion(SceneDocument scene, SceneElement element,
        LegacyReferenceCircularExtrusion extrusion, double? wallThickness = null)
    {
        AddLegacyExtrusionPlacement(scene, element, extrusion.Origin, extrusion.AxisX, extrusion.Displacement);
        var profile = new List<TrimBimProperty>(3);
        if (extrusion.ProfileName is string name)
            profile.Add(new("ProfileName", TrimBimPropertyKind.Text, name));
        profile.Add(new("Radius", TrimBimPropertyKind.Length, extrusion.Radius));
        if (wallThickness is double thickness)
            profile.Add(new("WallThickness", TrimBimPropertyKind.Length, thickness));

        string profileSetName = wallThickness.HasValue ? "IfcCircleHollowProfile" : "IfcCircleProfile";
        if (TrimBimSceneReader.AddSavedPropertySet(scene, profileSetName, profile, LegacyGeometryPropertyUnits) is int profileId)
            element.PropertySetIds.Add(profileId);
    }

    private static void AddLegacyRectangularExtrusions(SceneDocument scene, Dictionary<uint, int> objectIndices,
        IReadOnlyDictionary<uint, LegacyReferenceRectangularExtrusion> extrusions)
    {
        foreach (var (objectId, extrusion) in extrusions)
        {
            if (!objectIndices.TryGetValue(objectId, out int index)) continue;
            var element = scene.Elements[index + 1];
            AddLegacyExtrusionPlacement(scene, element, extrusion.Origin, extrusion.AxisX, extrusion.Displacement);

            var profile = new List<TrimBimProperty>(3);
            if (extrusion.ProfileName is string name)
                profile.Add(new("ProfileName", TrimBimPropertyKind.Text, name));
            profile.Add(new("XDim", TrimBimPropertyKind.Length, extrusion.XDimension));
            profile.Add(new("YDim", TrimBimPropertyKind.Length, extrusion.YDimension));
            if (TrimBimSceneReader.AddSavedPropertySet(scene, "IfcRectangleProfile", profile, LegacyGeometryPropertyUnits) is int profileId)
                element.PropertySetIds.Add(profileId);
        }
    }

    private static void AddLegacyExtrusionPlacement(SceneDocument scene, SceneElement element, ModelVector3D origin,
        ModelVector3D axisX, ModelVector3D displacement)
    {
        TrimBimProperty[] placement =
        [
            new("OriginX", TrimBimPropertyKind.Length, origin.X),
            new("OriginY", TrimBimPropertyKind.Length, origin.Y),
            new("OriginZ", TrimBimPropertyKind.Length, origin.Z),
            new("XDirX", TrimBimPropertyKind.Number, axisX.X),
            new("XDirY", TrimBimPropertyKind.Number, axisX.Y),
            new("XDirZ", TrimBimPropertyKind.Number, axisX.Z),
            new("ExtrusionX", TrimBimPropertyKind.Length, displacement.X),
            new("ExtrusionY", TrimBimPropertyKind.Length, displacement.Y),
            new("ExtrusionZ", TrimBimPropertyKind.Length, displacement.Z),
        ];
        if (TrimBimSceneReader.AddSavedPropertySet(scene, "Extrusion", placement, LegacyGeometryPropertyUnits) is int placementId)
            element.PropertySetIds.Add(placementId);
    }
}
