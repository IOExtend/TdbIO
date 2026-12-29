using IOScene;

namespace TdbIO.Scene;

internal static class CircularArcSampling
{
    private const double ChordErrorMetres = 0.0005;
    // Matching every arc against every distinct placement is quadratic when many
    // differently oriented placements share one curve set. Past this many distinct
    // linear transforms, use one conservative stretch bound for the whole set.
    private const int MaxDistinctPlacementTransforms = 64;

    internal readonly record struct LinearAxes(Vector3d X, Vector3d Y, Vector3d Z)
    {
        internal Vector3d Apply(Vector3d value) => new(
            X.X * value.X + Y.X * value.Y + Z.X * value.Z,
            X.Y * value.X + Y.Y * value.Y + Z.Y * value.Z,
            X.Z * value.X + Y.Z * value.Y + Z.Z * value.Z);

        internal double Stretch() => MaxStretch(X, Y, Z);
    }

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

    internal static double[] MaxArcStretches(IReadOnlyList<(Vector3d X, Vector3d Y)> radii,
        IReadOnlyList<bool> active, IEnumerable<LinearAxes> placements)
    {
        var scales = new double[radii.Count];
        Array.Fill(scales, 1);
        var distinct = new HashSet<LinearAxes>();
        foreach (var placement in placements) distinct.Add(placement);
        if (distinct.Count == 0) return scales;

        if (distinct.Count > MaxDistinctPlacementTransforms)
        {
            double stretch = 0;
            foreach (var placement in distinct)
                stretch = Math.Max(stretch, placement.Stretch());
            for (int i = 0; i < scales.Length; i++)
                if (active[i]) scales[i] = stretch;
            return scales;
        }

        for (int i = 0; i < radii.Count; i++)
        {
            if (!active[i]) continue;
            var (radiusX, radiusY) = radii[i];
            // An arc moves in the plane of its two radius vectors, so stretch normal to
            // that plane does not change its chord deviation. The ratio cancels the
            // placement-independent radius so it can scale the local radius bound.
            double local = MaxStretch(radiusX, radiusY, Vector3d.Zero);
            if (!double.IsFinite(local) || local == 0)
            {
                scales[i] = local;
                continue;
            }
            double best = 0;
            foreach (var placement in distinct)
            {
                double placed = MaxStretch(placement.Apply(radiusX), placement.Apply(radiusY), Vector3d.Zero);
                best = Math.Max(best, placed / local);
            }
            scales[i] = best;
        }
        return scales;
    }

    internal static double MaxStep(double radiusMetres, double angleLimit)
    {
        // Sagitta = 2 * radius * sin(step / 4)^2.
        double chordStep = 4 * Math.Asin(Math.Sqrt(Math.Min(1, ChordErrorMetres / (2 * radiusMetres))));
        return Math.Min(angleLimit, chordStep);
    }
}
