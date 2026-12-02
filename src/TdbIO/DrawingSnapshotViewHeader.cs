namespace TdbIO;

/// <summary>A view header in the graphic data of a drawing snapshot.</summary>
/// <param name="Offset">The byte offset of the view tag in the snapshot.</param>
/// <param name="Id">The stored view ID. The snapshot can contain reserved view IDs.</param>
/// <param name="PaperOrigin">The stored origin of the view in paper millimetres.</param>
/// <param name="StoredScale">The view scale as stored in the snapshot.</param>
/// <param name="StoredObjectCount">The object count in the header. An object can have multiple graphic records.</param>
/// <param name="ContentOffset">The snapshot offset immediately after the view header.</param>
public readonly record struct DrawingSnapshotViewHeader(long Offset, int Id, DrawingPoint2D PaperOrigin,
    double StoredScale, uint StoredObjectCount, long ContentOffset)
{
    /// <summary>The stored view coordinate system with its original axis points, or null if all nine values are zero.</summary>
    public DrawingViewCoordinateSystem? CoordinateSystem { get; internal init; }
}
