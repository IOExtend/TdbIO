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
    DrawingViewCoordinateSystem CoordinateSystem, double Field89, double Field97);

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
