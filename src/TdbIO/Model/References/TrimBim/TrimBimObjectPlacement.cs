namespace TdbIO;

/// <summary>A stored object placement in the TrimBIM cache's source coordinates.</summary>
/// <param name="ObjectIndex">The index of the object in the placement vector.</param>
/// <param name="ObjectGuid">The referenced source GUID for an IFC object, when available.</param>
/// <param name="Origin">The stored origin, in metres for IFC caches.</param>
/// <param name="AxisX">The stored X direction.</param>
/// <param name="AxisY">The stored Y direction.</param>
public readonly record struct TrimBimObjectPlacement(int ObjectIndex, Guid? ObjectGuid, ModelVector3D Origin,
    ModelVector3D AxisX, ModelVector3D AxisY)
{
    /// <summary>The source IFC GlobalId in its 22-character form, when available.</summary>
    public string? IfcGlobalId => ObjectGuid is Guid guid && guid != Guid.Empty ? Internal.IfcGuid.ToIfcGuid(guid) : null;

    /// <summary>Composes a local geometry placement with this object's placement in the cache.</summary>
    /// <param name="origin">The geometry origin in the object's coordinates.</param>
    /// <param name="axisX">The geometry's stored X direction.</param>
    /// <param name="axisY">The geometry's stored Y direction.</param>
    /// <param name="coordinateScale">The factor to convert both origins from cache units. Directions are unscaled.</param>
    /// <exception cref="ArgumentOutOfRangeException">The scale is not finite and positive.</exception>
    public TrimBimGeometryPlacement ResolveGeometryPlacement(ModelVector3D origin, ModelVector3D axisX,
        ModelVector3D axisY, double coordinateScale = 1)
    {
        if (!double.IsFinite(coordinateScale) || coordinateScale <= 0)
            throw new ArgumentOutOfRangeException(nameof(coordinateScale));

        var objectX = AxisX;
        var objectY = AxisY;
        var objectZ = objectX.Cross(objectY);
        var objectOrigin = ScaleOrigin(Origin);
        return new TrimBimGeometryPlacement(Apply(ScaleOrigin(origin), objectOrigin),
            Apply(axisX, default), Apply(axisY, default), Apply(axisX.Cross(axisY), default));

        ModelVector3D ScaleOrigin(ModelVector3D value) =>
            new(value.X * coordinateScale, value.Y * coordinateScale, value.Z * coordinateScale);

        ModelVector3D Apply(ModelVector3D value, ModelVector3D translation) => new(
            objectX.X * value.X + objectY.X * value.Y + objectZ.X * value.Z + translation.X,
            objectX.Y * value.X + objectY.Y * value.Y + objectZ.Y * value.Z + translation.Y,
            objectX.Z * value.X + objectY.Z * value.Y + objectZ.Z * value.Z + translation.Z);
    }
}

/// <summary>A geometry placement resolved in the TrimBIM cache's coordinate system.</summary>
/// <param name="Origin">The composed origin, expressed in cache units or the requested output units.</param>
/// <param name="AxisX">The composed X direction.</param>
/// <param name="AxisY">The composed Y direction.</param>
/// <param name="AxisZ">The composed Z direction.</param>
public readonly record struct TrimBimGeometryPlacement(ModelVector3D Origin, ModelVector3D AxisX,
    ModelVector3D AxisY, ModelVector3D AxisZ);
