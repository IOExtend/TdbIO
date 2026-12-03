namespace TdbIO.Internal;

// Local coordinates are longitudinal station, section width and section height.
internal sealed class StraightSectionBoltIntersection
{
    private readonly ModelVector3D origin;
    private readonly ModelVector3D direction;
    private readonly BoltAxisInterval bounds;
    private readonly ModelVector3D minimum;
    private readonly ModelVector3D maximum;
    private readonly double tolerance;
    private readonly List<double> breaks;

    private StraightSectionBoltIntersection(ModelVector3D origin, ModelVector3D direction, BoltAxisInterval bounds,
        ModelVector3D minimum, ModelVector3D maximum, double tolerance)
    {
        this.origin = origin;
        this.direction = direction;
        this.bounds = bounds;
        this.minimum = minimum;
        this.maximum = maximum;
        this.tolerance = tolerance;
        breaks = [bounds.Low, bounds.High];
    }

    internal static StraightSectionBoltIntersection? Clip(ModelVector3D origin, ModelVector3D direction,
        ModelVector3D minimum, ModelVector3D maximum, double tolerance)
    {
        if (BoltAxisInterval.Unbounded.Clip(origin.X, direction.X, minimum.X, maximum.X, tolerance) is not { } along ||
            along.Clip(origin.Y, direction.Y, minimum.Y, maximum.Y, tolerance) is not { } across ||
            across.Clip(origin.Z, direction.Z, minimum.Z, maximum.Z, tolerance) is not { } bounds ||
            !bounds.HasLength(tolerance))
            return null;

        return new(origin, direction, bounds, minimum, maximum, tolerance);
    }

    internal void AtWidth(double w) => AddBreak((w - origin.Y) / direction.Y);
    internal void AtHeight(double h) => AddBreak((h - origin.Z) / direction.Z);

    internal void AtCircle(double w, double h, double radius)
    {
        double speed = double.Hypot(direction.Y, direction.Z);
        if (!(radius > 0 && speed > 0))
            return;

        double u = direction.Y / speed, v = direction.Z / speed;
        double a = w - origin.Y, b = h - origin.Z;
        double distance = Math.Abs(a * v - b * u);
        if (!(distance <= radius))
            return;

        double center = a * u + b * v;
        double halfChord = Math.Sqrt((radius - distance) * (radius + distance));
        AddBreak((center - halfChord) / speed);
        AddBreak((center + halfChord) / speed);
    }

    internal IReadOnlyList<(ModelVector3D First, ModelVector3D Second)> GetSegments(
        ModelBoltFrame frame, ModelVector3D point, Func<double, double, bool> containsMaterial)
    {
        breaks.Sort();
        var segments = new List<(ModelVector3D First, ModelVector3D Second)>();
        BoltAxisInterval? current = null;
        for (int i = breaks.Count - 1; i > 0; i--)
        {
            double high = breaks[i], low = breaks[i - 1];
            if (high == low)
                continue;

            double middle = low + (high - low) / 2;
            double x = origin.X + direction.X * middle, w = origin.Y + direction.Y * middle, h = origin.Z + direction.Z * middle;
            if (x > minimum.X + tolerance && x < maximum.X - tolerance &&
                w > minimum.Y + tolerance && w < maximum.Y - tolerance &&
                h > minimum.Z + tolerance && h < maximum.Z - tolerance && containsMaterial(w, h))
                current = new(low, current?.High ?? high);
            else
            {
                AddSegment();
                current = null;
            }
        }
        AddSegment();
        return segments;

        void AddSegment()
        {
            if (current is { } interval && interval.HasLength(tolerance))
                segments.Add((frame.ToModelPoint(point with { Z = interval.High }), frame.ToModelPoint(point with { Z = interval.Low })));
        }
    }

    private void AddBreak(double z)
    {
        if (z > bounds.Low && z < bounds.High)
            breaks.Add(z);
    }
}
