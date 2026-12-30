using IOScene;

namespace TdbIO.Scene;

internal static class CircularArcSampling
{
    private const double ChordErrorMetres = 0.0005;
    // Matching every arc against every distinct placement is quadratic when many
    // differently oriented placements share one curve set. Past this many composed
    // linear transforms, use conservative envelopes for the whole set.
    private const int MaxExactPlacementTransforms = 64;
    private const double Roundoff = 32 * 2.2204460492503131e-16;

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
        var distinctHosts = HostStretches(hosts);

        bool exact = (long)distinct.Count * distinctHosts.Count <= MaxExactPlacementTransforms;
        Envelope envelope = default, aligned = default;
        LinearAxes frame = default;
        double frameError = double.PositiveInfinity;
        if (!exact)
        {
            Envelope outer = Envelope.Of(distinctHosts, Envelope.Identity);
            envelope = Envelope.Of(distinct, outer);
            for (int i = 0; i < radii.Count; i++)
            {
                if (!active[i] || !TryArcFrame(radii[i], out frame)) continue;
                // Project the columns in vector space before they are squared. Use one
                // extra frame for the whole set so work does not grow with arcs × placements.
                aligned = Envelope.Of(distinct.Select(map => new LinearAxes(
                    map.Apply(frame.X), map.Apply(frame.Y), map.Apply(frame.Z))), outer);
                // Cover the rounding of both basis changes, including leakage onto a long axis.
                frameError = distinct.Max(map => Roundoff * MaxStretch(map.X, map.Y, map.Z))
                    * distinctHosts.Max(host => MaxStretch(host.X, host.Y, host.Z));
                break;
            }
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
            else
            {
                placed = envelope.MaxStretch(radiusX, radiusY);
                if (double.IsFinite(frameError))
                    placed = Math.Min(placed, aligned.MaxStretch(InFrame(radiusX), InFrame(radiusY)) + frameError * local);
            }
            scales[i] = placed / local;
        }
        return scales;

        Vector3d InFrame(Vector3d v) => new(Vector3d.Dot(frame.X, v), Vector3d.Dot(frame.Y, v), Vector3d.Dot(frame.Z, v));
    }

    private static bool TryArcFrame((Vector3d X, Vector3d Y) radii, out LinearAxes frame)
    {
        Vector3d x = Unit(radii.X), normal = Vector3d.Cross(x, Unit(radii.Y));
        Vector3d z = Unit(normal);
        frame = new(x, Vector3d.Cross(z, x), z);
        // A coordinate-plane arc needs no change of basis. Parallel radii
        // also do not define a reliable frame for use by the other arcs.
        return MaxComponent(normal) > 0.5 && MaxComponent(z) < 1;

        static Vector3d Unit(Vector3d v)
        {
            double scale = MaxComponent(v);
            if (scale == 0 || !double.IsFinite(scale)) return Vector3d.Zero;
            v = new(v.X / scale, v.Y / scale, v.Z / scale);
            return v * (1 / Math.Sqrt(Vector3d.Dot(v, v)));
        }
    }

    private static HashSet<LinearAxes> HostStretches(IReadOnlyCollection<LinearAxes>? hosts)
    {
        var result = new HashSet<LinearAxes>();
        double uniform = 0;
        foreach (var host in hosts ?? [])
        {
            var (x, y, z) = host;
            double a = Vector3d.Dot(x, x), b = Vector3d.Dot(y, y), c = Vector3d.Dot(z, z);
            double xy = Math.Abs(Vector3d.Dot(x, y)), xz = Math.Abs(Vector3d.Dot(x, z)), yz = Math.Abs(Vector3d.Dot(y, z));
            double upper = Math.Max(a + xy + xz, Math.Max(b + xy + yz, c + xz + yz));
            double lower = Math.Min(a - xy - xz, Math.Min(b - xy - yz, c - xz - yz));
            if (double.IsFinite(upper) && lower > 0 && upper - lower <= upper * Roundoff)
            {
                // Uniform scales (including rigid links) differ only in their scalar bound.
                // Keep the largest one; allow for roundoff on a stored oblique frame.
                bool axisAligned = a == b && b == c && xy == 0 && xz == 0 && yz == 0
                    && IsOnAxis(x) && IsOnAxis(y) && IsOnAxis(z);
                double scale = axisAligned ? Math.Max(MaxComponent(x), Math.Max(MaxComponent(y), MaxComponent(z)))
                    : Math.Sqrt(upper) * (1 + Roundoff);
                uniform = Math.Max(uniform, scale);
            }
            else result.Add(host);
        }
        if (uniform > 0) result.Add(new(new(uniform, 0, 0), new(0, uniform, 0), new(0, 0, uniform)));
        if (result.Count == 0) result.Add(LinearAxes.Identity);
        return result;

        static bool IsOnAxis(Vector3d v) => (v.X != 0 ? 1 : 0) + (v.Y != 0 ? 1 : 0) + (v.Z != 0 ? 1 : 0) == 1;
    }

    internal static double MaxStep(double radiusMetres, double angleLimit)
    {
        // Sagitta = 2 * radius * sin(step / 4)^2.
        double chordStep = 4 * Math.Asin(Math.Sqrt(Math.Min(1, ChordErrorMetres / (2 * radiusMetres))));
        return Math.Min(angleLimit, chordStep);
    }

    private static double MaxComponent(Vector3d v) => Math.Max(Math.Abs(v.X), Math.Max(Math.Abs(v.Y), Math.Abs(v.Z)));

    // Per-axis normalization keeps Gram entries finite without suppressing short axes.
    private readonly record struct Envelope(Vector3d Scale, SymmetricMatrix Center, SymmetricMatrix Spread)
    {
        internal static Envelope Identity { get; } = new(new(1, 1, 1), new(1, 1, 1, 0, 0, 0), default);

        /// <summary>Bounds every transform of <paramref name="maps"/> followed by those of <paramref name="outer"/>.</summary>
        internal static Envelope Of(IEnumerable<LinearAxes> maps, Envelope outer)
        {
            double x = 0, y = 0, z = 0;
            foreach (var map in maps)
            {
                x = Math.Max(x, MaxComponent(outer.Scaled(map.X)));
                y = Math.Max(y, MaxComponent(outer.Scaled(map.Y)));
                z = Math.Max(z, MaxComponent(outer.Scaled(map.Z)));
            }

            var xx = new Range(); var yy = new Range(); var zz = new Range();
            var xy = new Range(); var xz = new Range(); var yz = new Range();
            // To compose envelopes without pairing up all the placements, dominate
            // the outer off-diagonal ranges by adding their row sums to its diagonal.
            var bound = outer.Center with
            {
                XX = outer.Center.XX + outer.Spread.XY + outer.Spread.XZ,
                YY = outer.Center.YY + outer.Spread.XY + outer.Spread.YZ,
                ZZ = outer.Center.ZZ + outer.Spread.XZ + outer.Spread.YZ,
            };
            foreach (var map in maps)
            {
                Vector3d a = Normalize(outer.Scaled(map.X), x);
                Vector3d b = Normalize(outer.Scaled(map.Y), y);
                Vector3d c = Normalize(outer.Scaled(map.Z), z);
                xx.Include(bound, a, a); yy.Include(bound, b, b); zz.Include(bound, c, c);
                xy.Include(bound, a, b); xz.Include(bound, a, c); yz.Include(bound, b, c);
            }

            // Raising the diagonal entries to their maxima already dominates each original matrix.
            return new Envelope(new(x, y, z), new(xx.Max, yy.Max, zz.Max, xy.Center, xz.Center, yz.Center),
                new(0, 0, 0, xy.Radius, xz.Radius, yz.Radius));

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
            // Restrict the entry ranges to the two arc directions before taking the
            // row sum. In particular a changing cross term to an unused axis costs nothing.
            double bound = Math.Max(Center.Dot(u, u) + Error(u, u), Center.Dot(v, v) + Error(v, v))
                + Math.Abs(Center.Dot(u, v)) + Error(u, v);
            return double.IsFinite(bound) ? scale * Math.Sqrt(Math.Max(0, bound)) : double.PositiveInfinity;
        }

        private Vector3d Scaled(Vector3d v) => new(Scale.X * v.X, Scale.Y * v.Y, Scale.Z * v.Z);

        private double Error(Vector3d a, Vector3d b) => Center.Error(a, b) + Spread.Dot(Abs(a), Abs(b));
    }

    private static Vector3d Abs(Vector3d v) => new(Math.Abs(v.X), Math.Abs(v.Y), Math.Abs(v.Z));

    private readonly record struct SymmetricMatrix(double XX, double YY, double ZZ, double XY, double XZ, double YZ)
    {
        internal double Dot(Vector3d a, Vector3d b) => a.X * (XX * b.X + XY * b.Y + XZ * b.Z) +
            a.Y * (XY * b.X + YY * b.Y + YZ * b.Z) + a.Z * (XZ * b.X + YZ * b.Y + ZZ * b.Z);

        // Bound cancellation against the magnitude of the terms, not against the rounded dot product.
        internal double Error(Vector3d a, Vector3d b) => Roundoff * new SymmetricMatrix(
            Math.Abs(XX), Math.Abs(YY), Math.Abs(ZZ), Math.Abs(XY), Math.Abs(XZ), Math.Abs(YZ))
            .Dot(Abs(a), Abs(b));
    }

    private struct Range
    {
        private double _min = double.PositiveInfinity;
        internal double Max { get; private set; } = double.NegativeInfinity;
        internal readonly double Radius => (Max - _min) / 2;
        internal readonly double Center => (Max + _min) / 2;

        public Range() { }

        internal void Include(SymmetricMatrix matrix, Vector3d a, Vector3d b)
        {
            double value = matrix.Dot(a, b), error = matrix.Error(a, b);
            _min = Math.Min(_min, value - error);
            Max = Math.Max(Max, value + error);
        }
    }
}
