namespace TdbIO;

/// <summary>A type-275 grid record in a drawing.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored drawing object identifier.</param>
/// <param name="ViewNumber">The stored number of the containing view.</param>
/// <param name="ModelObjectGuid">The stored GUID of the source model grid.</param>
/// <param name="TextHeadId">The stored text head ID from offset 173. The chain can be empty.</param>
public readonly record struct DrawingGrid(long Offset, uint Id, uint ViewNumber, Guid ModelObjectGuid, uint TextHeadId);

/// <summary>A type-302 grid line in a drawing.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored drawing object identifier.</param>
/// <param name="ViewNumber">The stored number of the containing view.</param>
/// <param name="GridId">The stored ID of the containing drawing grid.</param>
/// <param name="ModelObjectGuid">The stored GUID of the source model grid plane.</param>
/// <param name="FirstTextHeadId">The stored text head ID from offset 93. The chain can be empty.</param>
/// <param name="SecondTextHeadId">The stored text head ID from offset 113, or zero when absent.</param>
public readonly record struct DrawingGridLine(long Offset, uint Id, uint ViewNumber, uint GridId,
    Guid ModelObjectGuid, uint FirstTextHeadId, uint SecondTextHeadId);
