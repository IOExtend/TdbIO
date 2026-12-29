using IOScene;

namespace TdbIO.Scene;

internal static class CircularArcSampling
{
    private const double ChordErrorMetres = 0.0005;

    internal static double MaxStretch(Vector3d x, Vector3d y, Vector3d z)
    {
        // The largest absolute row sum of A^T A bounds its largest eigenvalue.
        // Unlike a column-length maximum, this also bounds shear; normalize first
        // to avoid overflow or underflow when forming dot products.
        double scale = Math.Max(MaxComponent(x), Math.Max(MaxComponent(y), MaxComponent(z)));
        if (scale == 0) return 0;
        if (!double.IsFinite(scale)) return double.PositiveInfinity;
        x = Normalize(x);
        y = Normalize(y);
        z = Normalize(z);
        double xy = Math.Abs(Vector3d.Dot(x, y));
        double xz = Math.Abs(Vector3d.Dot(x, z));
        double yz = Math.Abs(Vector3d.Dot(y, z));
        double bound = Math.Max(Vector3d.Dot(x, x) + xy + xz,
            Math.Max(Vector3d.Dot(y, y) + xy + yz, Vector3d.Dot(z, z) + xz + yz));
        return scale * Math.Sqrt(bound);

        Vector3d Normalize(Vector3d v) => new(v.X / scale, v.Y / scale, v.Z / scale);
        static double MaxComponent(Vector3d v) => Math.Max(Math.Abs(v.X), Math.Max(Math.Abs(v.Y), Math.Abs(v.Z)));
    }

    internal static double MaxArcStretch(Vector3d axisX, Vector3d axisY, Vector3d axisZ,
        Vector3d radiusX, Vector3d radiusY)
    {
        // An arc moves in the plane of its two radius vectors, so stretch normal to
        // that plane does not change its chord deviation. The ratio cancels the
        // placement-independent radius so it can scale the local radius bound.
        double local = MaxStretch(radiusX, radiusY, Vector3d.Zero);
        if (!double.IsFinite(local) || local == 0) return local;
        double placed = MaxStretch(Apply(radiusX), Apply(radiusY), Vector3d.Zero);
        return placed / local;

        Vector3d Apply(Vector3d value) => new(
            axisX.X * value.X + axisY.X * value.Y + axisZ.X * value.Z,
            axisX.Y * value.X + axisY.Y * value.Y + axisZ.Y * value.Z,
            axisX.Z * value.X + axisY.Z * value.Y + axisZ.Z * value.Z);
    }

    internal static double MaxStep(double radiusMetres, double angleLimit)
    {
        // Sagitta = 2 * radius * sin(step / 4)^2.
        double chordStep = 4 * Math.Asin(Math.Sqrt(Math.Min(1, ChordErrorMetres / (2 * radiusMetres))));
        return Math.Min(angleLimit, chordStep);
    }
}
