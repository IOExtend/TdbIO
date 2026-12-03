namespace TdbIO;

/// <summary>A verified bolt center in one snapshot view and on its model-space view plane.</summary>
/// <param name="ViewPoint">The saved center in view-relative paper millimetres.</param>
/// <param name="ModelPlanePoint">The same center projected onto the model-space view plane.</param>
public readonly record struct DrawingBoltCenter(DrawingPoint2D ViewPoint, DrawingPoint3D ModelPlanePoint)
{
    /// <summary>The diameter in model millimetres when the saved curves at this center agree on a positive radius.</summary>
    public double? DrawnDiameter { get; internal init; }
}

/// <summary>A drawing's complete observed bolt center pattern, verified against its model bolt group.</summary>
/// <param name="ViewId">The snapshot view identifier.</param>
/// <param name="DrawingObjectId">The linked drawing object identifier.</param>
/// <param name="BoltGroupId">The model object identifier of the bolt group.</param>
/// <param name="Centers">The distinct centers in graphic order.</param>
public readonly record struct DrawingBoltPatternProjection(int ViewId, uint DrawingObjectId, int BoltGroupId,
    IReadOnlyList<DrawingBoltCenter> Centers);
