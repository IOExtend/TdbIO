using IOScene;

namespace TdbIO.Scene;

internal static class CircularArcSampling
{
    private const double ChordErrorMetres = 0.0005;
    // Matching every arc against every distinct placement is quadratic when many
    // differently oriented placements share one curve set. Past this many composed
    // linear transforms, use one conservative envelope of them for the whole set.
    private const int MaxExactPlacementTransforms = 64;

    internal readonly record struct LinearAxes(Vector3d X, Vector3d Y, Vector3d Z)
    {
        internal static LinearAxes Identity { get; } = new(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));

        internal Vector3d Apply(Vector3d value) => new(
            X.X * value.X + Y.X * value.Y + Z.X * value.Z,
            X.Y * value.X + Y.Y * value.Y + Z.Y * value.Z,
            X.Z * value.X + Y.Z * value.Y + Z.Z * value.Z);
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
    }

    /// <summary>The factor by which each arc's radius grows under its largest placement.</summary>
    /// <remarks>A placement in <paramref name="placements"/> applies first, then one in <paramref name="hosts"/>.</remarks>
    internal static double[] MaxArcStretches(IReadOnlyList<(Vector3d X, Vector3d Y)> radii,
        IReadOnlyList<bool> active, IEnumerable<LinearAxes> placements, IReadOnlyCollection<LinearAxes>? hosts = null)
    {
        var scales = new double[radii.Count];
        Array.Fill(scales, 1);
        var distinct = new HashSet<LinearAxes>(placements);
        if (distinct.Count == 0) distinct.Add(LinearAxes.Identity);
        var distinctHosts = new HashSet<LinearAxes>(hosts ?? []);
        if (distinctHosts.Count == 0) distinctHosts.Add(LinearAxes.Identity);

        bool exact = (long)distinct.Count * distinctHosts.Count <= MaxExactPlacementTransforms;
        Envelope envelope = exact ? default
            : Envelope.Of(distinct, Envelope.Of(distinctHosts, Envelope.Identity));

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
            double placed = 0;
            if (exact)
            {
                foreach (var host in distinctHosts)
                {
                    foreach (var placement in distinct)
                        placed = Math.Max(placed, MaxStretch(host.Apply(placement.Apply(radiusX)),
                            host.Apply(placement.Apply(radiusY)), Vector3d.Zero));
                }
            }
            else placed = envelope.MaxStretch(radiusX, radiusY);
            scales[i] = placed / local;
        }
        return scales;
    }

    internal static double MaxStep(double radiusMetres, double angleLimit)
    {
        // Sagitta = 2 * radius * sin(step / 4)^2.
        double chordStep = 4 * Math.Asin(Math.Sqrt(Math.Min(1, ChordErrorMetres / (2 * radiusMetres))));
        return Math.Min(angleLimit, chordStep);
    }

    private static double MaxComponent(Vector3d v) => Math.Max(Math.Abs(v.X), Math.Max(Math.Abs(v.Y), Math.Abs(v.Z)));

    // Bounds the placed length of any local vector v under every transform of a set by
    // (scale * v)^T Bound (scale * v). Scaling each local axis on its own keeps a long axis
    // that an arc does not use from widening the bound for the axes it does use.
    private readonly record struct Envelope(Vector3d Scale, SymmetricMatrix Bound)
    {
        internal static Envelope Identity { get; } = new(new(1, 1, 1), new(1, 1, 1, 0, 0, 0));

        /// <summary>Bounds every transform of <paramref name="maps"/> followed by those of <paramref name="outer"/>.</summary>
        internal static Envelope Of(IReadOnlyCollection<LinearAxes> maps, Envelope outer)
        {
            double x = 0, y = 0, z = 0;
            foreach (var map in maps)
            {
                x = Math.Max(x, MaxComponent(outer.Scaled(map.X)));
                y = Math.Max(y, MaxComponent(outer.Scaled(map.Y)));
                z = Math.Max(z, MaxComponent(outer.Scaled(map.Z)));
            }

            var min = new SymmetricMatrix(double.MaxValue, double.MaxValue, double.MaxValue,
                double.MaxValue, double.MaxValue, double.MaxValue);
            var max = new SymmetricMatrix(double.MinValue, double.MinValue, double.MinValue,
                double.MinValue, double.MinValue, double.MinValue);
            foreach (var map in maps)
            {
                Vector3d a = Normalize(outer.Scaled(map.X), x);
                Vector3d b = Normalize(outer.Scaled(map.Y), y);
                Vector3d c = Normalize(outer.Scaled(map.Z), z);
                var gram = new SymmetricMatrix(outer.Bound.Dot(a, a), outer.Bound.Dot(b, b), outer.Bound.Dot(c, c),
                    outer.Bound.Dot(a, b), outer.Bound.Dot(a, c), outer.Bound.Dot(b, c));
                min = new(Math.Min(min.XX, gram.XX), Math.Min(min.YY, gram.YY), Math.Min(min.ZZ, gram.ZZ),
                    Math.Min(min.XY, gram.XY), Math.Min(min.XZ, gram.XZ), Math.Min(min.YZ, gram.YZ));
                max = new(Math.Max(max.XX, gram.XX), Math.Max(max.YY, gram.YY), Math.Max(max.ZZ, gram.ZZ),
                    Math.Max(max.XY, gram.XY), Math.Max(max.XZ, gram.XZ), Math.Max(max.YZ, gram.YZ));
            }

            // Each matrix differs from the midpoint by at most the half range of every entry.
            // Adding the row sums of those half ranges to the diagonal dominates any such difference.
            double xy = (max.XY - min.XY) / 2, xz = (max.XZ - min.XZ) / 2, yz = (max.YZ - min.YZ) / 2;
            var bound = new SymmetricMatrix(max.XX + xy + xz, max.YY + xy + yz, max.ZZ + xz + yz,
                (max.XY + min.XY) / 2, (max.XZ + min.XZ) / 2, (max.YZ + min.YZ) / 2);
            return new Envelope(new(x, y, z), bound);

            static Vector3d Normalize(Vector3d v, double scale) =>
                scale == 0 ? Vector3d.Zero : new(v.X / scale, v.Y / scale, v.Z / scale);
        }

        internal double MaxStretch(Vector3d radiusX, Vector3d radiusY)
        {
            Vector3d u = Scaled(radiusX), v = Scaled(radiusY);
            double scale = Math.Max(MaxComponent(u), MaxComponent(v));
            if (scale == 0) return 0;
            if (!double.IsFinite(scale)) return double.PositiveInfinity;
            u = new(u.X / scale, u.Y / scale, u.Z / scale);
            v = new(v.X / scale, v.Y / scale, v.Z / scale);
            double bound = Math.Max(Bound.Dot(u, u), Bound.Dot(v, v)) + Math.Abs(Bound.Dot(u, v));
            return scale * Math.Sqrt(bound);
        }

        private Vector3d Scaled(Vector3d v) => new(Scale.X * v.X, Scale.Y * v.Y, Scale.Z * v.Z);
    }

    private readonly record struct SymmetricMatrix(double XX, double YY, double ZZ, double XY, double XZ, double YZ)
    {
        internal double Dot(Vector3d a, Vector3d b) => a.X * (XX * b.X + XY * b.Y + XZ * b.Z) +
            a.Y * (XY * b.X + YY * b.Y + YZ * b.Z) + a.Z * (XZ * b.X + YZ * b.Y + ZZ * b.Z);
    }
}
