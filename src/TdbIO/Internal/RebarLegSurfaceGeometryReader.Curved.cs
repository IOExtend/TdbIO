namespace TdbIO.Internal;

internal static partial class RebarLegSurfaceGeometryReader
{
    // The selector normal can be rounded independently of the saved point.
    private const double ChordNormalTolerance = 2e-8;
    private const int MaximumChordCount = 1024;

    internal static IReadOnlyList<ModelRebarLegSurfaceContour> ReadCurved(ModelPart part, RebarLegSurfacePick pick,
        ProfileCatalogDocument? profileCatalog)
    {
        if (part.ResolveRectangularPolybeamGeometry(applyFittings: false) is not { } stock ||
            FindChord(stock, pick) is not { } selection ||
            !FittingsPreserveSide(part, selection) ||
            ReadCuts(part, profileCatalog) is not { } cuts)
            return [];

        var contours = new List<ModelRebarLegSurfaceContour>(selection.Count);
        var start = PointAt(0);
        var up = new ModelVector3D(0, 0, 1);
        for (int i = 0; i < selection.Count; i++)
        {
            var end = PointAt(i + 1);
            var topStart = Along(start, up, stock.Height);
            var topEnd = Along(end, up, stock.Height);
            ModelVector3D[] face = selection.IsInner
                ? [end, start, topStart, topEnd]
                : [start, end, topEnd, topStart];
            if (ReadFace(face, cuts, i == selection.Index ? pick.Point : null) is not { } contour ||
                (contours.Count > 0 && !SharesVerticalEdge(contours[^1].OuterBoundary, contour.OuterBoundary, start)))
                return [];
            contours.Add(contour);
            start = end;
        }
        return contours.AsReadOnly();

        ModelVector3D PointAt(int index) =>
            Along(stock.BottomCenter, Radial(stock.ReferenceRadial, selection.AngleAt(index)), selection.Arc.Radius);
    }

    private static ChordSelection? FindChord(ModelRectangularPolybeamGeometry stock, RebarLegSurfacePick pick)
    {
        var offset = Delta(pick.Point, stock.BottomCenter);
        if (!(offset.Z >= -PlaneTolerance && offset.Z <= stock.Height + PlaneTolerance) ||
            Math.Abs(pick.Normal.Z) > Math.Sqrt(2 * ChordNormalTolerance))
            return null;
        var x = stock.ReferenceRadial;
        double angle = Math.Atan2(-offset.X * x.Y + offset.Y * x.X, offset.Dot(x));
        double angleTolerance = PlaneTolerance / stock.InnerBoundary.Radius;
        if (angle < -angleTolerance) angle += Math.Tau;
        if (angle < -angleTolerance || angle > stock.InnerBoundary.EndAngleRadians + angleTolerance)
            return null;

        ChordSelection? match = null;
        foreach (bool inner in new[] { false, true })
        {
            var arc = inner ? stock.InnerBoundary : stock.OuterBoundary;
            for (int count = 1; count <= MaximumChordCount; count++)
            {
                double step = arc.SweepRadians / count;
                int at = Math.Clamp((int)Math.Floor((angle - arc.StartAngleRadians) / step), 0, count - 1);
                for (int i = Math.Max(0, at - 1); i <= Math.Min(count - 1, at + 1); i++)
                {
                    double start = arc.StartAngleRadians + i * step;
                    if (angle < start - angleTolerance || angle > start + step + angleTolerance)
                        continue;
                    var radial = Radial(stock.ReferenceRadial, start + step / 2);
                    if (Math.Abs(offset.Dot(radial) - arc.Radius * Math.Cos(step / 2)) > PlaneTolerance ||
                        pick.Normal.Dot(radial) * (inner ? -1 : 1) < 1 - ChordNormalTolerance)
                        continue;
                    if (match is not null)
                        return null;
                    match = new(arc, inner, count, i);
                }
            }
        }
        return match;
    }

    private static bool FittingsPreserveSide(ModelPart part, ChordSelection selection)
    {
        if (part.PlaneOperations.Count == 0)
            return true;
        if (part.PolybeamPath is not { } path ||
            part.ResolveRectangularPolybeamGeometry() is not { HasEndFitting: true } fitted)
            return false;

        const double endpointTolerance = 0.001;
        foreach (var operation in part.PlaneOperations)
        {
            if (!operation.IsFitting || Math.Abs(operation.Normal.Z) > DirectionTolerance)
                return false;
            double first = Delta(path.Vertices[0], operation.Origin).Dot(operation.Normal);
            double last = Delta(path.Vertices[^1], operation.Origin).Dot(operation.Normal);
            if ((Math.Abs(first) <= endpointTolerance) == (Math.Abs(last) <= endpointTolerance))
                return false;
        }
        var arc = selection.IsInner ? fitted.InnerBoundary : fitted.OuterBoundary;
        double tolerance = PlaneTolerance / arc.Radius;
        // The stored chord pattern ends on the original arc when a fitting leaves the side intact or extends it.
        return arc.StartAngleRadians <= selection.Arc.StartAngleRadians + tolerance &&
            arc.EndAngleRadians >= selection.Arc.EndAngleRadians - tolerance;
    }

    private static bool SharesVerticalEdge(IReadOnlyList<ModelVector3D> first,
        IReadOnlyList<ModelVector3D> second, ModelVector3D station)
    {
        var spans = VerticalSpans(first).ToArray();
        return VerticalSpans(second).Any(b => spans.Any(a =>
            Math.Min(a.Top, b.Top) - Math.Max(a.Bottom, b.Bottom) > PlaneTolerance));

        IEnumerable<(double Bottom, double Top)> VerticalSpans(IReadOnlyList<ModelVector3D> loop)
        {
            for (int i = 0; i < loop.Count; i++)
            {
                var a = loop[i];
                var b = loop[(i + 1) % loop.Count];
                if (AtStation(a) && AtStation(b))
                    yield return (Math.Min(a.Z, b.Z), Math.Max(a.Z, b.Z));
            }
        }

        bool AtStation(ModelVector3D point) =>
            double.Hypot(point.X - station.X, point.Y - station.Y) <= PlaneTolerance;
    }

    private static ModelVector3D Radial(ModelVector3D axis, double angle)
    {
        var (sin, cos) = Math.SinCos(angle);
        return new(axis.X * cos - axis.Y * sin, axis.Y * cos + axis.X * sin, 0);
    }

    private readonly record struct ChordSelection(ModelPolybeamBoundaryArc Arc, bool IsInner, int Count, int Index)
    {
        internal double AngleAt(int index) => Arc.StartAngleRadians + Arc.SweepRadians * index / Count;
    }
}
