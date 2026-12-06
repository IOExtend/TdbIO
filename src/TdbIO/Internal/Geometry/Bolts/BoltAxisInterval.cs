namespace TdbIO.Internal;

internal readonly record struct BoltAxisInterval(double Low, double High)
{
    internal static BoltAxisInterval Unbounded => new(double.NegativeInfinity, double.PositiveInfinity);

    internal bool HasLength(double tolerance) =>
        double.IsFinite(Low) && double.IsFinite(High) && High - Low > tolerance;

    internal BoltAxisInterval? Clip(double offset, double rate, double minimum, double maximum, double tolerance)
    {
        if (rate == 0)
            return offset > minimum + tolerance && offset < maximum - tolerance ? this : null;

        double a = (minimum - offset) / rate, b = (maximum - offset) / rate;
        var clipped = new BoltAxisInterval(Math.Max(Low, Math.Min(a, b)), Math.Min(High, Math.Max(a, b)));
        return clipped.High - clipped.Low > tolerance ? clipped : null;
    }
}
