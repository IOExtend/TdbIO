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

    /// <summary>The circle center, or null when the chord or sagitta does not define a finite circle.</summary>
    public DrawingPoint2D? GetCenter()
    {
        double dx = End.X - Start.X, dy = End.Y - Start.Y;
        if (SagittaRatio == 0 || !float.IsFinite(SagittaRatio) || dx == 0 && dy == 0) return null;

        double s = SagittaRatio;
        double offset = (1 - 4 * s * s) / (8 * s);
        double x = Start.X + dx / 2 - dy * offset;
        double y = Start.Y + dy / 2 + dx * offset;
        return double.IsFinite(x) && double.IsFinite(y) ? new DrawingPoint2D(x, y) : null;
    }
}
