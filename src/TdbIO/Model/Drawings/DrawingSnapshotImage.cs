namespace TdbIO;

/// <summary>An image reference in a drawing snapshot.</summary>
/// <param name="Position">The stored XY position in view-relative paper millimetres.</param>
/// <param name="Size">The image width and height in paper millimetres.</param>
/// <param name="StoredMetric">The raw field after the size, or null for the older command that omits it.</param>
/// <param name="ResourceName">The image resource name as stored.</param>
public readonly record struct DrawingSnapshotImage(DrawingPoint2D Position, DrawingSize Size,
    float? StoredMetric, string ResourceName);
