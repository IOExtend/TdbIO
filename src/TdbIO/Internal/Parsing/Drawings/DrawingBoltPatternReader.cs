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

        if (new ModelVector3D(frame.XAxisPoint.X - frame.Origin.X, frame.XAxisPoint.Y - frame.Origin.Y,
                frame.XAxisPoint.Z - frame.Origin.Z).Unit() is not { } u ||
            new ModelVector3D(frame.YAxisPoint.X - frame.Origin.X, frame.YAxisPoint.Y - frame.Origin.Y,
                frame.YAxisPoint.Z - frame.Origin.Z).Unit() is not { } v ||
            new ModelVector3D(second.X - first.X, second.Y - first.Y, second.Z - first.Z).Unit() is not { } x ||
            Math.Abs(u.Dot(v)) > 1e-6 || Math.Abs(x.Dot(u.Cross(v))) > 1e-6)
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
        var paperOrigin = new DrawingPoint2D(origin.Dot(u) / scale, origin.Dot(v) / scale);
        var xAxis = new DrawingPoint2D(x.Dot(u) / scale, x.Dot(v) / scale);
        if (!MatchesPattern(0, 0) &&
            (bolt.StoredPositioning is not { SupportsBoltPlanarOffsets: true } placement ||
                !MatchesPattern(placement.Field4, placement.PlaneOffset)))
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

    private readonly record struct CircleObservation(DrawingPoint2D Point, double? Radius);
}
