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
    private readonly List<(double Parameter, int Axis)> faceBreaks = [];
    private readonly List<double> arcBreaks = [];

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

        TrackOuterFace(origin.X, direction.X, minimum.X, maximum.X, 0);
        TrackOuterFace(origin.Y, direction.Y, minimum.Y, maximum.Y, 1);
        TrackOuterFace(origin.Z, direction.Z, minimum.Z, maximum.Z, 2);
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

    internal void AtWidth(double w, bool isFace = true) => AddPlaneBreak((w - origin.Y) / direction.Y, 1, isFace);
    internal void AtHeight(double h, bool isFace = true) => AddPlaneBreak((h - origin.Z) / direction.Z, 2, isFace);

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
        AddArcBreak((center - halfChord) / speed);
        AddArcBreak((center + halfChord) / speed);
    }

    internal IReadOnlyList<BoltFacePassage> GetSegments(ModelBoltFrame frame, ModelVector3D point,
        ModelVector3D lengthAxis, ModelVector3D widthAxis, ModelVector3D heightAxis, Func<double, double, bool> containsMaterial)
    {
        breaks.Sort();
        var segments = new List<BoltFacePassage>();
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
            if (current is not { } interval || !interval.HasLength(tolerance)) return;

            segments.Add(new(frame.ToModelPoint(point with { Z = interval.High }),
                frame.ToModelPoint(point with { Z = interval.Low }), FaceNormal(interval.High), FaceNormal(interval.Low)));
        }

        ModelVector3D? FaceNormal(double parameter) => PlaneAxisAt(parameter) switch
        {
            0 => lengthAxis,
            1 => widthAxis,
            2 => heightAxis,
            _ => null,
        };
    }

    private void TrackOuterFace(double offset, double rate, double low, double high, int axis)
    {
        if (rate == 0) return;

        faceBreaks.Add(((low - offset) / rate, axis));
        faceBreaks.Add(((high - offset) / rate, axis));
    }

    private void AddPlaneBreak(double parameter, int axis, bool isFace)
    {
        if (parameter > bounds.Low && parameter < bounds.High)
            breaks.Add(parameter);
        if (isFace && parameter >= bounds.Low - tolerance && parameter <= bounds.High + tolerance)
            faceBreaks.Add((parameter, axis));
    }

    private void AddArcBreak(double parameter)
    {
        if (parameter > bounds.Low && parameter < bounds.High)
            breaks.Add(parameter);
        if (parameter >= bounds.Low - tolerance && parameter <= bounds.High + tolerance)
            arcBreaks.Add(parameter);
    }

    private int? PlaneAxisAt(double parameter)
    {
        if (arcBreaks.Any(value => Math.Abs(value - parameter) <= tolerance)) return null;

        int? axis = null;
        foreach (var face in faceBreaks)
        {
            if (Math.Abs(face.Parameter - parameter) > tolerance) continue;
            if (axis.HasValue && axis != face.Axis) return null;
            axis = face.Axis;
        }
        return axis;
    }
}
