namespace TdbIO;

/// <summary>A view record of a drawing.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored record identifier.</param>
/// <param name="Number">The stored number used by view-local records.</param>
public readonly record struct DrawingView(long Offset, uint Id, uint Number);

/// <summary>A stored link from a drawing record of type 264 to the drawing's text section.</summary>
/// <param name="RowOffset">The offset of the row flag in the unpacked file.</param>
/// <param name="FieldOffset">The offset of the link field relative to the row flag.</param>
/// <param name="ObjectId">The stored record identifier.</param>
/// <param name="ViewNumber">The stored number of the containing view.</param>
/// <param name="TextHeadId">The stored ID of the head of a text chain.</param>
public readonly record struct DrawingMarkTextLink(
    long RowOffset, int FieldOffset, uint ObjectId, uint ViewNumber, uint TextHeadId);
