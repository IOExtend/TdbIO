namespace TdbIO.Internal;

internal static partial class GeneratedReinforcementLegSurfaceReader
{
    private const double Tolerance = 1e-6;

    internal static ModelGeneratedReinforcementGeometry? Read(ModelGeneratedReinforcementGroup group,
        ReinforcementCatalog? catalog, ProfileCatalogDocument? profileCatalog, bool curved)
    {
        if (catalog is null || group is not
            {
                StoredPlaneOperationCount: 0,
                StoredBounds: { } bounds,
                Members.Count: >= 2 and var count,
                Source:
                {
                    ModifierIds.Count: 0, Splices.Count: 0, StoredPlaneOperationCount: 0,
                    LegSurfaceIds.Count: > 0 and var surfaceCount, LegSurfaces: var surfaces,
                    StoredSubtype9Definition:
                    {
                        StoredFrame: { } frame,
                        Attributes: { Text12: { } grade, Text16: { } size },
                        Elements8.Count: 0,
                        Elements12: [{ Points: { Count: >= 2 } guide, StoredSettings:
                            {
                                Field20: 1, Field24: 1, RequestedBarCount: null,
                                Values: [> 0 and var inset, >= 0 and var endInset, > 0 and var pitch]
                            } }],
                    },
                } source,
            } ||
            surfaces.Count != surfaceCount || !Finite(bounds.Min) || !Finite(bounds.Max) || IsCurved(bounds) != curved ||
            !(bounds.Max.Z - bounds.Min.Z > Tolerance) ||
            !double.IsFinite(pitch) || !double.IsFinite(inset) || !double.IsFinite(endInset) ||
            !Near(frame.AxisX.Dot(frame.AxisY), 0) ||
            !catalog.TryGetActualDiameter(grade, size, out double diameter) || inset < diameter / 2)
            return null;

        var layout = new Guide(guide, inset, endInset, pitch);
        var axes = curved
            ? ReadCurved(group, source, frame, layout, profileCatalog)
            : ReadPlanar(bounds, frame, surfaces, layout, count, profileCatalog);
        return axes is null ? null : new(grade, size, diameter, null, Array.AsReadOnly(axes));
    }

    private static ModelStraightReinforcementAxis[]? ReadPlanar(ReinforcementGroupBounds bounds,
        ModelReinforcementFrame frame, IReadOnlyList<ModelRebarLegSurface> surfaces, Guide guide, int count,
        ProfileCatalogDocument? profileCatalog)
    {
        var (min, max) = bounds;
        bool alongX = max.X - min.X > Tolerance;
        var basis = new WallFrame(frame, alongX);
        double first = basis.Station(min), last = basis.Station(max);
        double position = basis.Depth(min);
        double span = last - first;
        if (!Near(position, basis.Depth(max)) ||
            !MatchesPitch(span, count, guide.Pitch) ||
            !MatchesGuide(basis, guide.Points, first, last))
            return null;

        if (FindWall(surfaces, basis, position, guide.Inset, profileCatalog) is not { } wall ||
            SectionAt(wall, first) is not { } start || SectionAt(wall, last) is not { } end)
            return null;

        double bottomInset = min.Z - Math.Min(start.Bottom, end.Bottom);
        double topInset = Math.Max(start.Top, end.Top) - max.Z;
        if (bottomInset < -Tolerance || topInset < -Tolerance ||
            !HasLinearBounds(wall, first, last, start, end))
            return null;

        var axes = new ModelStraightReinforcementAxis[count];
        for (int i = 0; i < count; i++)
        {
            double station = i == count - 1 ? last : first + i * guide.Pitch;
            if (SectionAt(wall, station) is not { } section ||
                !Near(section.Bottom, Interpolate(start.Bottom, end.Bottom, station)) ||
                !Near(section.Top, Interpolate(start.Top, end.Top, station)))
                return null;
            double lower = section.Bottom + bottomInset, upper = section.Top - topInset;
            var lowerPoint = basis.ToModel(station, position, lower);
            var upperPoint = basis.ToModel(station, position, upper);
            if (!(upper - lower > Tolerance) || !Finite(lowerPoint) || !Finite(upperPoint))
                return null;
            axes[i] = new(lowerPoint, upperPoint);
        }
        return axes;

        double Interpolate(double a, double b, double station) => a + (b - a) * ((station - first) / span);
    }

    private static bool MatchesGuide(WallFrame frame, IReadOnlyList<GeometryListPoint> points, double first, double last)
    {
        if (points.Any(point => !ReinforcementContourSectionReader.IsStraightVertex(point) ||
            !Near(point.Position.Z, points[0].Position.Z)))
            return false;

        int matching = 0;
        for (int i = 1; i < points.Count; i++)
        {
            var a = points[i - 1].Position;
            var b = points[i].Position;
            double start = frame.Station(a), end = frame.Station(b);
            if (Near(frame.Depth(a), frame.Depth(b)) &&
                first >= Math.Min(start, end) - Tolerance && last <= Math.Max(start, end) + Tolerance)
                matching++;
        }
        return matching == 1;
    }

    private static ModelVector3D[]? FindWall(IReadOnlyList<ModelRebarLegSurface> surfaces, WallFrame frame,
        double position, double inset, ProfileCatalogDocument? profileCatalog)
    {
        ModelVector3D[]? match = null;
        foreach (var surface in surfaces)
        {
            if (surface.ResolveModelPick() is not { } pick)
                return null;
            if (surface.ParentPart?.PolybeamPath is not null)
                continue;

            double alignment = frame.DepthAxis.Dot(pick.Normal);
            if (!Near(Math.Abs(alignment), 1) ||
                !Near((frame.Depth(frame.ToLocal(pick.Point)) - position) * Math.Sign(alignment), inset))
                continue;
            if (match is not null ||
                surface.ResolvePlanarContour(profileCatalog) is not { Holes.Count: 0 } contour)
                return null;
            var vertices = contour.OuterBoundary.Select(frame.ToLocal).ToArray();
            double depth = frame.Depth(vertices[0]);
            if (!Near((depth - position) * Math.Sign(alignment), inset) ||
                vertices.Any(vertex => !Near(frame.Depth(vertex), depth)))
                return null;
            match = vertices.Select(frame.ToSection).ToArray();
        }
        return match;
    }

    private static (double Bottom, double Top)? SectionAt(IReadOnlyList<ModelVector3D> wall, double station)
    {
        var elevations = new List<double>(2);
        for (int i = 0; i < wall.Count; i++)
        {
            var a = wall[i];
            var b = wall[(i + 1) % wall.Count];
            double u = a.X - station, v = b.X - station;
            if (Near(u, 0))
                Add(a.Z);
            else if (!Near(v, 0) && (u > 0) != (v > 0))
                Add(a.Z + (b.Z - a.Z) * (u / (u - v)));
        }
        return elevations is [var low, var high] && !Near(low, high) ? (Math.Min(low, high), Math.Max(low, high)) : null;

        void Add(double value)
        {
            if (!elevations.Any(previous => Near(previous, value)))
                elevations.Add(value);
        }
    }

    private static bool HasLinearBounds(IReadOnlyList<ModelVector3D> wall, double first, double last,
        (double Bottom, double Top) start, (double Bottom, double Top) end)
    {
        foreach (var point in wall)
        {
            if (point.X <= first + Tolerance || point.X >= last - Tolerance) continue;
            double fraction = (point.X - first) / (last - first);
            if (!Near(point.Z, start.Bottom + (end.Bottom - start.Bottom) * fraction) &&
                !Near(point.Z, start.Top + (end.Top - start.Top) * fraction))
                return false;
        }
        return true;
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= Tolerance;

    private static bool MatchesPitch(double span, int count, double pitch) =>
        span > (count - 2) * pitch + Tolerance && span <= (count - 1) * pitch + Tolerance;

    private static bool IsCurved(ReinforcementGroupBounds bounds) =>
        bounds.Max.X - bounds.Min.X > Tolerance && bounds.Max.Y - bounds.Min.Y > Tolerance;

    private static bool Finite(ModelVector3D v) =>
        double.IsFinite(v.X) && double.IsFinite(v.Y) && double.IsFinite(v.Z);

    private readonly record struct Guide(IReadOnlyList<GeometryListPoint> Points, double Inset, double EndInset, double Pitch);

    private readonly record struct WallFrame(ModelReinforcementFrame Frame, bool AlongX)
    {
        internal ModelVector3D DepthAxis => AlongX ? Frame.AxisY : Frame.AxisX;
        internal double Station(ModelVector3D point) => AlongX ? point.X : point.Y;
        internal double Depth(ModelVector3D point) => AlongX ? point.Y : point.X;

        internal ModelVector3D ToLocal(ModelVector3D point)
        {
            var d = new ModelVector3D(point.X - Frame.Origin.X, point.Y - Frame.Origin.Y, point.Z - Frame.Origin.Z);
            double x = d.Dot(Frame.AxisX), y = d.Dot(Frame.AxisY);
            // The two stored directions are normalized independently.
            double skew = Frame.AxisX.Dot(Frame.AxisY);
            double inverse = 1 / (1 - skew * skew);
            return new((x - skew * y) * inverse, (y - skew * x) * inverse, d.Dot(Frame.AxisZ));
        }

        internal ModelVector3D ToSection(ModelVector3D point) => new(Station(point), 0, point.Z);

        internal ModelVector3D ToModel(double station, double depth, double height) =>
            Frame.ToModelPoint(AlongX ? new(station, depth, height) : new(depth, station, height));
    }
}
