namespace TdbIO.Scene;

internal static class CircularArcSampling
{
    private const double ChordErrorMetres = 0.0005;

    internal static double MaxStep(double radiusMetres, double angleLimit)
    {
        // Sagitta = 2 * radius * sin(step / 4)^2.
        double chordStep = 4 * Math.Asin(Math.Sqrt(Math.Min(1, ChordErrorMetres / (2 * radiusMetres))));
        return Math.Min(angleLimit, chordStep);
    }
}
