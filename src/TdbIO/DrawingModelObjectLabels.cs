namespace TdbIO;

/// <summary>A stored pair of a model object GUID and a label text link.</summary>
/// <param name="ModelObjectGuid">The stored GUID. The corresponding object may be absent from the current model.</param>
/// <param name="TextHeadId">The stored ID of the head of a text chain in this drawing.</param>
public readonly record struct DrawingModelObjectLabelReference(Guid ModelObjectGuid, uint TextHeadId);

/// <summary>A drawing row that stores model object GUIDs and their label text links.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored row identifier.</param>
/// <param name="DrawingObjectId">The stored drawing object identifier.</param>
/// <param name="Field9">The raw value at offset 9 from the row flag.</param>
/// <param name="First">The first stored reference.</param>
/// <param name="Second">The second stored reference.</param>
/// <param name="Third">The third stored reference, or null if both of its fields are zero.</param>
public readonly record struct DrawingModelObjectLabelLink(long Offset, uint Id, uint DrawingObjectId, uint Field9,
    DrawingModelObjectLabelReference First, DrawingModelObjectLabelReference Second, DrawingModelObjectLabelReference? Third);
