namespace TdbIO;

/// <summary>A symbol reference in a drawing snapshot.</summary>
/// <param name="Position">The stored XY position in view-relative paper millimetres.</param>
/// <param name="RotationRadians">The stored rotation in radians in the XY plane.</param>
/// <param name="StoredMetric1">The first raw single-precision field after the rotation.</param>
/// <param name="StoredMetric2">The second raw single-precision field after the rotation.</param>
/// <param name="StoredField">The raw 32-bit field before the symbol index.</param>
/// <param name="Index">The stored symbol index within the resource.</param>
/// <param name="ResourceName">The symbol resource name as stored.</param>
public readonly record struct DrawingSnapshotSymbol(DrawingPoint2D Position, float RotationRadians,
    float StoredMetric1, float StoredMetric2, uint StoredField, byte Index, string ResourceName);
