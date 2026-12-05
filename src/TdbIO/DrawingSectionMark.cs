namespace TdbIO;

/// <summary>A stored straight section mark in a drawing.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored object identifier within the drawing.</param>
/// <param name="ViewNumber">The number of the view containing the mark.</param>
/// <param name="Field13">The raw value at byte offset 13 from the row flag.</param>
/// <param name="FirstPoint">The first stored XYZ point of the mark.</param>
/// <param name="SecondPoint">The second stored XYZ point of the mark.</param>
/// <param name="TextHeadId401">The text chain head ID at byte offset 401, or zero.</param>
/// <param name="TextHeadId405">The text chain head ID at byte offset 405, or zero.</param>
/// <param name="TextHeadId609">The text chain head ID at byte offset 609, or zero.</param>
/// <param name="TextHeadId613">The text chain head ID at byte offset 613, or zero.</param>
public readonly record struct DrawingSectionMark(long Offset, uint Id, uint ViewNumber, uint Field13,
    DrawingPoint3D FirstPoint, DrawingPoint3D SecondPoint, uint TextHeadId401, uint TextHeadId405,
    uint TextHeadId609, uint TextHeadId613)
{
    /// <summary>The stored number of the section view, or null when the mark has no stored reference.</summary>
    public uint? SectionViewNumber { get; init; }
}
