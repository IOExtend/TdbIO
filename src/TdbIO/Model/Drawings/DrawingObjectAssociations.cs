namespace TdbIO;

/// <summary>A stored association between a drawing object and a model object.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored association identifier.</param>
/// <param name="TypeCode">The stored code of the association.</param>
/// <param name="DrawingObjectId">The stored ID of the object in the drawing.</param>
/// <param name="ModelObjectGuid">The stored GUID of the object in the model. The object may be absent from the current model.</param>
public readonly record struct DrawingModelObjectAssociation(long Offset, uint Id, uint TypeCode, uint DrawingObjectId,
    Guid ModelObjectGuid);

/// <summary>A stored association between a drawing plug-in and another drawing object.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored association identifier.</param>
/// <param name="PluginId">The stored drawing object ID of the plug-in.</param>
/// <param name="DrawingObjectId">The stored ID of the associated object in the same drawing.</param>
public readonly record struct DrawingPluginObjectLink(long Offset, uint Id, uint PluginId, uint DrawingObjectId);
