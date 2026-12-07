namespace TdbIO;

/// <summary>A drawing object of stored type 278 with its local coordinate system.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored object identifier within the drawing.</param>
/// <param name="ViewNumber">The stored number of the containing view.</param>
/// <param name="Field13">The raw value at byte offset 13 from the row flag.</param>
/// <param name="CoordinateSystem">The three stored points defining the object's coordinate system.</param>
/// <param name="Field89">The raw double at byte offset 89 from the row flag.</param>
/// <param name="Field97">The raw double at byte offset 97 from the row flag.</param>
public readonly record struct DrawingType278Object(long Offset, uint Id, uint ViewNumber, uint Field13,
    DrawingViewCoordinateSystem CoordinateSystem, double Field89, double Field97)
{
    /// <summary>The ID of the first geometry point record, or zero when there is no stored chain.</summary>
    public uint GeometryHeadId { get; init; }
}

/// <summary>A geometry group record in a drawing.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored geometry group identifier.</param>
/// <param name="Field5">The raw value at byte offset 5 from the row flag.</param>
public readonly record struct DrawingGeometryGroup(long Offset, uint Id, uint Field5);

/// <summary>A stored type-279 association from a drawing object to a geometry group.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored association identifier.</param>
/// <param name="DrawingObjectId">The stored ID of the source type-278 object.</param>
/// <param name="GroupId">The stored ID of the geometry group in the same drawing.</param>
public readonly record struct DrawingGeometryGroupLink(long Offset, uint Id, uint DrawingObjectId, uint GroupId);

/// <summary>A point record in a stored drawing geometry chain.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored record identifier.</param>
/// <param name="TypeCode">The stored record type.</param>
/// <param name="NextId">The ID of the next record, or zero at the end of the chain.</param>
/// <param name="Points">The XYZ points in stored order, or empty for an unrecognized type.</param>
public readonly record struct DrawingGeometryPointRecord(long Offset, uint Id, uint TypeCode, uint NextId,
    ReadOnlyMemory<DrawingPoint3D> Points);
