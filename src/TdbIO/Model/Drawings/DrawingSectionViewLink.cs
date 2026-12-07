namespace TdbIO;

/// <summary>A stored link between a section view and a straight section mark.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored link identifier within the drawing.</param>
/// <param name="SectionViewNumber">The stored number of the section view.</param>
/// <param name="SectionMarkId">The stored object ID of the section mark.</param>
public readonly record struct DrawingSectionViewLink(long Offset, uint Id, uint SectionViewNumber, uint SectionMarkId);
