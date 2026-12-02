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
