namespace TdbIO;

/// <summary>A stored entry in the drawing's object index.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="TypeCode">The stored object type code.</param>
/// <param name="Id">The stored object identifier within the drawing.</param>
/// <param name="ViewNumber">The stored view number. The drawing may have no view record with this number.</param>
/// <param name="RelatedObjectId">The stored related object identifier, or zero when no identifier is stored.</param>
public readonly record struct DrawingObjectIndexEntry(long Offset, uint TypeCode, uint Id, uint ViewNumber,
    uint RelatedObjectId);
