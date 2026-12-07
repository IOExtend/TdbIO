namespace TdbIO;

/// <summary>The stored direction from one view to another on the drawing sheet.</summary>
public enum DrawingViewPlacementDirection : uint
{
    /// <summary>The record does not specify a direction.</summary>
    Unspecified = 0,
    /// <summary>The related view has a greater paper Y coordinate.</summary>
    PositiveY = 1,
    /// <summary>The related view has a greater paper X coordinate.</summary>
    PositiveX = 2,
    /// <summary>The related view has a smaller paper Y coordinate.</summary>
    NegativeY = 3,
    /// <summary>The related view has a smaller paper X coordinate.</summary>
    NegativeX = 4,
}

/// <summary>A stored drawing view placement record.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The identifier of the placement record within the drawing.</param>
/// <param name="ViewNumber">The stored number of the source view.</param>
/// <param name="StoredRelatedViewNumber">The raw value in the related view field.</param>
/// <param name="Direction">The stored direction code, including unspecified and unrecognized values.</param>
/// <param name="StoredCode">The raw value following the direction code.</param>
/// <param name="RawTail">The original bytes following the stored code.</param>
public readonly record struct DrawingViewPlacementLink(long Offset, uint Id, uint ViewNumber,
    uint StoredRelatedViewNumber, DrawingViewPlacementDirection Direction, uint StoredCode, ReadOnlyMemory<byte> RawTail)
{
    /// <summary>The stored number of the related view when the direction identifies a placement link.</summary>
    public uint? RelatedViewNumber => Direction is DrawingViewPlacementDirection.PositiveY or
        DrawingViewPlacementDirection.PositiveX or DrawingViewPlacementDirection.NegativeY or
        DrawingViewPlacementDirection.NegativeX ? StoredRelatedViewNumber : null;
}
