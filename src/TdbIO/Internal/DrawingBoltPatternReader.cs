namespace TdbIO.Internal;

internal static class DrawingBoltPatternReader
{
    private const double CenterTolerance = 1e-5;

    public static IReadOnlyList<DrawingBoltCenter>? Match(DrawingSnapshotViewHeader view,
        IEnumerable<DrawingSnapshotGraphicObject> graphics, ModelBolt bolt)
    {
        if (view.CoordinateSystem is not { } frame || !(view.StoredScale > 0) || !double.IsFinite(view.StoredScale) ||
            bolt.FirstPoint is not { } first || bolt.SecondPoint is not { } second ||
            bolt.StoredPointList?.Points is not { Count: > 0 } points ||
            points.Any(point => point.Position.Z != 0 || point.Code != 0))
            return null;

        if (Unit(frame.XAxisPoint.X - frame.Origin.X, frame.XAxisPoint.Y - frame.Origin.Y,
                frame.XAxisPoint.Z - frame.Origin.Z) is not { } u ||
            Unit(frame.YAxisPoint.X - frame.Origin.X, frame.YAxisPoint.Y - frame.Origin.Y,
                frame.YAxisPoint.Z - frame.Origin.Z) is not { } v ||
            Unit(second.X - first.X, second.Y - first.Y, second.Z - first.Z) is not { } x ||
            Math.Abs(Dot(u, v)) > 1e-6 || Math.Abs(Dot(x, Cross(u, v))) > 1e-6)
            return null;

        var centers = new List<CircleObservation>();
        foreach (var graphic in graphics)
        {
            foreach (var circle in graphic.Circles) AddCenter(circle.Center, circle.Radius);
            foreach (var arc in graphic.Arcs)
                if (arc.GetCenter() is { } center)
                    AddCenter(center, double.Hypot(arc.Start.X - center.X, arc.Start.Y - center.Y));
        }
        if (centers.Count != points.Count) return null;

        var origin = new ModelVector3D(first.X - frame.Origin.X, first.Y - frame.Origin.Y, first.Z - frame.Origin.Z);
        double scale = view.StoredScale;
        var paperOrigin = new DrawingPoint2D(Dot(origin, u) / scale, Dot(origin, v) / scale);
        var xAxis = new DrawingPoint2D(Dot(x, u) / scale, Dot(x, v) / scale);
        if (!MatchesPattern(0, 0) &&
            (bolt.StoredPositioning is not { Field8: 0, Field12: 0, Field16: 0, Field20: 0, Field24: 0, PlaneCode: 0,
                Field36: 0, Field40: 0, DepthCode: 0 } placement || !MatchesPattern(placement.Field4, placement.PlaneOffset)))
            return null;

        return centers.Select(center => new DrawingBoltCenter(center.Point, view.ToModelPlanePoint(center.Point)!.Value)
            { DrawnDiameter = center.Radius * 2 * scale })
            .ToList().AsReadOnly();

        bool MatchesPattern(double offsetX, double offsetY) =>
            Matches(points, centers, paperOrigin, xAxis, 1, offsetX, offsetY) ||
            Matches(points, centers, paperOrigin, xAxis, -1, offsetX, offsetY);

        void AddCenter(DrawingPoint2D point, double radius)
        {
            double diameter = radius * 2 * view.StoredScale;
            double? validRadius = radius > 0 && double.IsFinite(diameter) ? radius : null;
            int i = centers.FindIndex(center => Near(center.Point, point));
            if (i < 0)
                centers.Add(new(point, validRadius));
            else if (centers[i].Radius is not { } previous || validRadius is null || Math.Abs(previous - radius) > CenterTolerance)
                centers[i] = centers[i] with { Radius = null };
        }
    }

    private static bool Matches(IReadOnlyList<GeometryListPoint> points, List<CircleObservation> centers,
        DrawingPoint2D origin, DrawingPoint2D axis, int side, double offsetX, double offsetY)
    {
        var taken = new bool[centers.Count];
        foreach (var item in points)
        {
            double x = item.Position.X + offsetX, y = item.Position.Y + offsetY;
            var projected = new DrawingPoint2D(origin.X + x * axis.X - side * y * axis.Y,
                origin.Y + x * axis.Y + side * y * axis.X);
            int found = -1;
            for (int i = 0; i < centers.Count; i++)
            {
                if (!Near(centers[i].Point, projected)) continue;
                if (found >= 0 || taken[i]) return false;
                found = i;
            }
            if (found < 0) return false;
            taken[found] = true;
        }
        return true;
    }

    private static bool Near(DrawingPoint2D a, DrawingPoint2D b) => double.Hypot(a.X - b.X, a.Y - b.Y) <= CenterTolerance;

    private static ModelVector3D? Unit(double x, double y, double z)
    {
        double length = double.Hypot(double.Hypot(x, y), z);
        return double.IsFinite(length) && length > 0 ? new ModelVector3D(x / length, y / length, z / length) : null;
    }

    private static double Dot(ModelVector3D a, ModelVector3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static ModelVector3D Cross(ModelVector3D a, ModelVector3D b) =>
        new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    private readonly record struct CircleObservation(DrawingPoint2D Point, double? Radius);
}
