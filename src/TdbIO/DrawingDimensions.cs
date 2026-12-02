namespace TdbIO;

/// <summary>A type-256 drawing dimension.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored dimension identifier.</param>
/// <param name="ViewNumber">The stored view number.</param>
/// <param name="DimensionSetId">The stored ID of the containing dimension set.</param>
/// <param name="StartPoint">The first endpoint as stored.</param>
/// <param name="EndPoint">The second endpoint as stored.</param>
/// <param name="StoredDirection">The stored three-component direction.</param>
/// <param name="MarkTextHeadId">The stored text chain ID of the mark XML, or zero when absent.</param>
/// <param name="DimensionMarkTextHeadId">The stored text chain ID of the dimension mark XML, or zero when absent.</param>
public readonly record struct DrawingDimension(long Offset, uint Id, uint ViewNumber, uint DimensionSetId,
    DrawingPoint3D StartPoint, DrawingPoint3D EndPoint, DrawingPoint3D StoredDirection,
    uint MarkTextHeadId, uint DimensionMarkTextHeadId);

/// <summary>A type-257 dimension set in a drawing.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored dimension set identifier.</param>
/// <param name="ViewNumber">The stored view number.</param>
public readonly record struct DrawingDimensionSet(long Offset, uint Id, uint ViewNumber);

/// <summary>A stored association between a dimension, its set and a model object.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored link identifier.</param>
/// <param name="DimensionSetId">The stored dimension set identifier.</param>
/// <param name="DimensionId">The stored dimension identifier.</param>
/// <param name="ModelObjectGuid">The stored GUID of the model object.</param>
public readonly record struct DrawingDimensionModelObjectLink(long Offset, uint Id, uint DimensionSetId,
    uint DimensionId, Guid ModelObjectGuid);
