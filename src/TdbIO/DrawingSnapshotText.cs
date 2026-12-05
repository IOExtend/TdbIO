namespace TdbIO;

/// <summary>A text command in a drawing snapshot.</summary>
/// <param name="Position">The stored XY position in view-relative paper millimetres.</param>
/// <param name="RotationRadians">The stored rotation in radians in the XY plane.</param>
/// <param name="Height">The stored text height in paper millimetres.</param>
/// <param name="StoredMetric">The raw numeric field after height and before the string lengths.</param>
/// <param name="Contents">The stored text.</param>
/// <param name="FontName">The stored font name, including any style suffix.</param>
public readonly record struct DrawingSnapshotText(DrawingPoint2D Position, float RotationRadians, float Height,
    float StoredMetric, string Contents, string FontName);
