namespace TdbIO;

/// <summary>A circular arc in a drawing coordinate system.</summary>
/// <param name="Start">The first endpoint.</param>
/// <param name="End">The second endpoint.</param>
/// <param name="SagittaRatio">The signed ratio of the arc's sagitta to its chord length.
/// A positive value indicates a counterclockwise sweep in the XY plane.</param>
public readonly record struct DrawingArcSegment(DrawingPoint2D Start, DrawingPoint2D End, float SagittaRatio)
{
    /// <summary>The signed included angle in radians.</summary>
    public double SweepRadians => 4 * Math.Atan(2.0 * SagittaRatio);
}
