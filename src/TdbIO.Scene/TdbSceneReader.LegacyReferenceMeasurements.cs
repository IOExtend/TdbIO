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

    private static readonly Dictionary<TrimBimPropertyKind, TrimBimPropertyUnit> LegacyMetrePropertyUnits = new()
    {
        [TrimBimPropertyKind.Length] = new(TrimBimPropertyKind.Length, "METRE", 1, 1),
        [TrimBimPropertyKind.Volume] = new(TrimBimPropertyKind.Volume, "CUBIC_METRE", 1, 1),
    };

    private static void AddLegacyOrientedBounds(SceneDocument scene, Dictionary<uint, int> objectIndices,
        IReadOnlyDictionary<uint, LegacyReferenceOrientedBounds> orientedBounds)
    {
        foreach (var (objectId, bounds) in orientedBounds)
        {
            if (!objectIndices.TryGetValue(objectId, out int index)) continue;
            var size = bounds.Size;
            TrimBimProperty[] properties =
            [
                new("Size X", TrimBimPropertyKind.Length, size.X),
                new("Size Y", TrimBimPropertyKind.Length, size.Y),
                new("Size Z", TrimBimPropertyKind.Length, size.Z),
            ];
            if (TrimBimSceneReader.AddSavedPropertySet(scene, "Saved oriented bounds", properties,
                LegacyMetrePropertyUnits) is int setId)
                scene.Elements[index + 1].PropertySetIds.Add(setId);
        }
    }

    private static void AddLegacyObjectMeasurements(SceneDocument scene, Dictionary<uint, int> objectIndices,
        IReadOnlyDictionary<uint, LegacyReferenceObjectMeasurements> measurements,
        IReadOnlyDictionary<uint, LegacyReferenceGeometryValues>? calculatedGeometry)
    {
        foreach (var (objectId, values) in measurements)
        {
            if (!objectIndices.TryGetValue(objectId, out int index)) continue;
            var boundsCenter = values.AxisAlignedBoundsCenter;
            var centroid = values.VolumeCentroid;
            TrimBimProperty[] center =
            [
                new("Bounds center X", TrimBimPropertyKind.Length, boundsCenter.X),
                new("Bounds center Y", TrimBimPropertyKind.Length, boundsCenter.Y),
                new("Bounds center Z", TrimBimPropertyKind.Length, boundsCenter.Z),
            ];
            IReadOnlyList<TrimBimProperty> properties = calculatedGeometry?.ContainsKey(objectId) == true ? center :
            [
                new("Volume", TrimBimPropertyKind.Volume, values.Volume),
                new("Volume centroid X", TrimBimPropertyKind.Length, centroid.X),
                new("Volume centroid Y", TrimBimPropertyKind.Length, centroid.Y),
                new("Volume centroid Z", TrimBimPropertyKind.Length, centroid.Z),
                .. center,
            ];
            if (TrimBimSceneReader.AddSavedPropertySet(scene, "Saved mesh measurements", properties,
                LegacyMetrePropertyUnits) is int setId)
                scene.Elements[index + 1].PropertySetIds.Add(setId);
        }
    }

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
        var radius = new TrimBimProperty("Radius", TrimBimPropertyKind.Length, extrusion.Radius);
        if (wallThickness is double thickness)
            AddLegacyProfile(scene, element, "IfcCircleHollowProfile", extrusion.ProfileName,
                [radius, new("WallThickness", TrimBimPropertyKind.Length, thickness)]);
        else
            AddLegacyProfile(scene, element, "IfcCircleProfile", extrusion.ProfileName, [radius]);
    }

    private static void AddLegacyRectangularExtrusions(SceneDocument scene, Dictionary<uint, int> objectIndices,
        IReadOnlyDictionary<uint, LegacyReferenceRectangularExtrusion> extrusions)
    {
        foreach (var (objectId, extrusion) in extrusions)
        {
            if (!objectIndices.TryGetValue(objectId, out int index)) continue;
            var element = scene.Elements[index + 1];
            AddLegacyExtrusionPlacement(scene, element, extrusion.Origin, extrusion.AxisX, extrusion.Displacement);

            AddLegacyProfile(scene, element, "IfcRectangleProfile", extrusion.ProfileName,
                [new("XDim", TrimBimPropertyKind.Length, extrusion.XDimension), new("YDim", TrimBimPropertyKind.Length, extrusion.YDimension)]);
        }
    }

    private static void AddLegacyISectionExtrusions(SceneDocument scene, Dictionary<uint, int> objectIndices,
        IReadOnlyDictionary<uint, LegacyReferenceISectionExtrusion> extrusions)
    {
        foreach (var (objectId, extrusion) in extrusions)
        {
            if (!objectIndices.TryGetValue(objectId, out int index)) continue;
            var element = scene.Elements[index + 1];
            AddLegacyExtrusionPlacement(scene, element, extrusion.Origin, extrusion.AxisX, extrusion.Displacement);
            var section = extrusion.Section;
            AddLegacyProfile(scene, element, "IfcIShapeProfile", extrusion.ProfileName,
            [
                new("OverallWidth", TrimBimPropertyKind.Length, section.Width),
                new("OverallDepth", TrimBimPropertyKind.Length, section.Height),
                new("WebThickness", TrimBimPropertyKind.Length, section.WebThickness),
                new("FlangeThickness", TrimBimPropertyKind.Length, section.FlangeThickness),
                new("FilletRadius", TrimBimPropertyKind.Length, section.RootRadius),
            ]);
        }
    }

    private static void AddLegacyAngleExtrusions(SceneDocument scene, Dictionary<uint, int> objectIndices,
        IReadOnlyDictionary<uint, LegacyReferenceAngleExtrusion> extrusions)
    {
        foreach (var (objectId, extrusion) in extrusions)
        {
            if (!objectIndices.TryGetValue(objectId, out int index)) continue;
            var element = scene.Elements[index + 1];
            AddLegacyExtrusionPlacement(scene, element, extrusion.Origin, extrusion.AxisX, extrusion.Displacement);
            var section = extrusion.Section;
            AddLegacyProfile(scene, element, "IfcLShapeProfile", extrusion.ProfileName,
            [
                new("Depth", TrimBimPropertyKind.Length, section.Height),
                new("Width", TrimBimPropertyKind.Length, section.Width),
                new("Thickness", TrimBimPropertyKind.Length, section.Thickness),
                new("FilletRadius", TrimBimPropertyKind.Length, extrusion.RootRadius),
            ]);
        }
    }

    private static void AddLegacyChannelExtrusions(SceneDocument scene, Dictionary<uint, int> objectIndices,
        IReadOnlyDictionary<uint, LegacyReferenceChannelExtrusion> extrusions)
    {
        foreach (var (objectId, extrusion) in extrusions)
        {
            if (!objectIndices.TryGetValue(objectId, out int index)) continue;
            var element = scene.Elements[index + 1];
            AddLegacyExtrusionPlacement(scene, element, extrusion.Origin, extrusion.AxisX, extrusion.Displacement);
            AddLegacyProfile(scene, element, "IfcUShapeProfile", extrusion.ProfileName,
            [
                new("Depth", TrimBimPropertyKind.Length, extrusion.Depth),
                new("FlangeWidth", TrimBimPropertyKind.Length, extrusion.FlangeWidth),
                new("WebThickness", TrimBimPropertyKind.Length, extrusion.WebThickness),
                new("FlangeThickness", TrimBimPropertyKind.Length, extrusion.FlangeThickness),
                new("FilletRadius", TrimBimPropertyKind.Length, extrusion.RootRadius),
            ]);
        }
    }

    private static void AddLegacyCustomExtrusions(SceneDocument scene, Dictionary<uint, int> objectIndices,
        IReadOnlyDictionary<uint, LegacyReferenceCustomExtrusion> extrusions)
    {
        foreach (var (objectId, extrusion) in extrusions)
        {
            if (!objectIndices.TryGetValue(objectId, out int index)) continue;
            var element = scene.Elements[index + 1];
            AddLegacyExtrusionPlacement(scene, element, extrusion.Origin, extrusion.AxisX, extrusion.Displacement);
            AddLegacyProfile(scene, element, "CustomProfile", extrusion.ProfileName ?? string.Empty, []);
        }
    }

    private static void AddLegacyProfile(SceneDocument scene, SceneElement element, string setName, string? profileName,
        IReadOnlyList<TrimBimProperty> dimensions)
    {
        IReadOnlyList<TrimBimProperty> properties = profileName == null ? dimensions
            : [new TrimBimProperty("ProfileName", TrimBimPropertyKind.Text, profileName), .. dimensions];
        if (TrimBimSceneReader.AddSavedPropertySet(scene, setName, properties, LegacyGeometryPropertyUnits) is int profileId)
            element.PropertySetIds.Add(profileId);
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
