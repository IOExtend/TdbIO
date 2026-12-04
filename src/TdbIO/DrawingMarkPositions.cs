namespace TdbIO;

/// <summary>A stored link from a drawing mark to a mark position record.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored link identifier.</param>
/// <param name="MarkId">The stored drawing object ID of the mark.</param>
/// <param name="PositionId">The stored drawing object ID of the mark position.</param>
public readonly record struct DrawingMarkPositionLink(long Offset, uint Id, uint MarkId, uint PositionId);

/// <summary>Two stored coordinate pairs of a type-311 drawing object.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored drawing object ID of the mark position.</param>
/// <param name="FirstX">The X coordinate of the first pair.</param>
/// <param name="FirstY">The Y coordinate of the first pair.</param>
/// <param name="SecondX">The X coordinate of the second pair.</param>
/// <param name="SecondY">The Y coordinate of the second pair.</param>
/// <param name="Field61">The raw value at offset 61 from the row flag.</param>
public readonly record struct DrawingMarkPosition(long Offset, uint Id, double FirstX, double FirstY,
    double SecondX, double SecondY, uint Field61);

/// <summary>A stored plane label reference in a drawing.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored reference ID.</param>
/// <param name="ObjectId">The stored owner ID, which can be absent from the drawing's object index.</param>
/// <param name="TextHeadId">The ID of the plane label's text chain in the same drawing.</param>
/// <param name="FirstPair">The pair stored at offset 17 from the row flag.</param>
/// <param name="SecondPair">The pair stored at offset 33 from the row flag.</param>
public readonly record struct DrawingPlaneLabelReference(long Offset, uint Id, uint ObjectId, uint TextHeadId,
    DrawingPoint2D FirstPair, DrawingPoint2D SecondPair);
