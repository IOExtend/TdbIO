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
    uint MarkTextHeadId, uint DimensionMarkTextHeadId)
{
    /// <summary>The reference point of the set as stored in the dimension row.</summary>
    public DrawingPoint3D StoredSetReferencePoint { get; init; }

    /// <summary>The signed offset from the start point to the dimension line, in paper millimetres.</summary>
    public double PaperLineOffset { get; init; }

    /// <summary>Gets a point on the dimension line in the stored view coordinates.</summary>
    /// <param name="view">The geometry of this dimension's view, from the same drawing.</param>
    /// <returns>The start point displaced along the stored direction by the scaled line offset.</returns>
    /// <exception cref="ArgumentException">The view number differs from the dimension's view number.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The stored view scale is nonpositive or nonfinite.</exception>
    /// <exception cref="InvalidOperationException">The resulting position is nonfinite.</exception>
    public DrawingPoint3D GetLinePoint(DrawingViewGeometry view)
    {
        if (view.View.Number != ViewNumber)
            throw new ArgumentException("View number does not match the dimension's view.", nameof(view));

        double scale = view.StoredScale;
        if (!double.IsFinite(scale) || scale <= 0)
            throw new ArgumentOutOfRangeException(nameof(view), "The stored scale must be positive and finite.");

        double offset = scale < 1 ? PaperLineOffset / scale : PaperLineOffset * scale;
        var point = new DrawingPoint3D(StartPoint.X + offset * StoredDirection.X,
            StartPoint.Y + offset * StoredDirection.Y, StartPoint.Z + offset * StoredDirection.Z);
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y) || !double.IsFinite(point.Z))
            throw new InvalidOperationException("The dimension line point must be finite.");
        return point;
    }
}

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

/// <summary>A stored reference from a dimension to a model object in a full-width or compact section.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="SectionOrdinal">The zero-based ordinal of the source section.</param>
/// <param name="Id">The stored reference identifier.</param>
/// <param name="DimensionId">The stored dimension identifier.</param>
/// <param name="StoredCode">The stored 32-bit code before the GUID.</param>
/// <param name="ModelObjectGuid">The stored GUID of the model object.</param>
/// <param name="RawTail">The original bytes following the GUID.</param>
public readonly record struct DrawingDimensionObjectReference(long Offset, int SectionOrdinal, uint Id,
    uint DimensionId, uint StoredCode, Guid ModelObjectGuid, ReadOnlyMemory<byte> RawTail);

/// <summary>A stored reference from a dimension set to a model object.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored reference identifier within the drawing.</param>
/// <param name="DimensionSetId">The stored dimension set ID, which may be absent from the drawing's set table.</param>
/// <param name="ModelObjectGuid">The stored model object GUID, or an empty GUID when absent.</param>
/// <param name="RawTail">The original bytes following the GUID.</param>
public readonly record struct DrawingDimensionSetObjectReference(long Offset, uint Id, uint DimensionSetId,
    Guid ModelObjectGuid, ReadOnlyMemory<byte> RawTail);
