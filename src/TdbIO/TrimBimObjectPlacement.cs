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
}
