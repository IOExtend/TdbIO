namespace TdbIO;

/// <summary>A circle in a drawing coordinate system.</summary>
/// <param name="Center">The stored center point.</param>
/// <param name="Radius">The stored radius.</param>
public readonly record struct DrawingCircle(DrawingPoint2D Center, float Radius);
