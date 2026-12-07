namespace TdbIO.Internal;

internal static class GeneratedReinforcementLegFaceReader
{
    private const double Tolerance = 1e-6;

    internal static ModelReinforcementBarGeometry? Read(ModelGeneratedReinforcementGroup group, ReinforcementCatalog? catalog)
    {
        if (catalog is null || group is not
            {
                StoredBounds: { } bounds, StoredPlaneOperationCount: 0, Members.Count: >= 2 and var count,
                Source:
                {
                    StoredPlaneOperationCount: 0,
                    HasAttachedLegSurfaceOrModifier: false,
                    StoredSubtype9Definition:
                    {
                       StoredFrame: { } frame,
                        Attributes: { Text12: { } grade, Text16: { } size, Field24: >= 0 and var radius },
                        Elements12: [{ Points: [var start, var end], StoredSettings: { Field24: 1 } settings }],
                    } definition,
                },
            } || !catalog.TryGetActualDiameter(grade, size, out double diameter) ||
            !ReinforcementContourSectionReader.IsStraightVertex(start) ||
            !ReinforcementContourSectionReader.IsStraightVertex(end) ||
            !Near(frame.AxisX.Dot(frame.AxisY), 0) || !Near(start.Position.Y, end.Position.Y) ||
            !Near(start.Position.Z, end.Position.Z))
            return null;

        var (min, max) = bounds;
        double span = max.X - min.X;
        if (!(span > Tolerance) || min.X < start.Position.X - Tolerance || max.X > end.Position.X + Tolerance)
            return null;

        // Counted layer-2 contours span the whole inset guide. The offset chain uses the saved group extent.
        bool counted = settings.RequestedBarCount == count && settings.Values is [var firstInset, var lastInset] &&
            firstInset >= 0 && lastInset >= 0 &&
            Near(min.X, start.Position.X + firstInset) && Near(max.X, end.Position.X - lastInset);
        double step = span / (count - 1);
        if (!counted)
        {
            if (settings is not { Field20: 0, RequestedBarCount: null, Values: [var lead, var trail, var pitch] } ||
                lead < 0 || trail < 0 || !Near(min.X, start.Position.X + lead) || max.X > end.Position.X - trail + Tolerance ||
                !(pitch > Tolerance && span > (count - 2) * pitch + Tolerance && span <= (count - 1) * pitch + Tolerance))
                return null;
            step = pitch;
        }

        var faces = definition.Elements8;
        if (counted ? faces.Count == 0 : faces.Count < 4)
            return null;
        var sections = new List<FaceSection>(faces.Count);
        foreach (var face in faces)
        {
            if (face is not { LegFacePlacement: { } placement, Points: { Count: 4 } points } ||
                placement.Layer != (counted ? 2 : 1) || counted && (placement.Reversed || placement.Offset != 0) ||
                ReadSection(points, placement, min.X, max.X) is not { } section)
                return null;
            sections.Add(section);
        }

        var direction = sections[0].Rate;
        if (counted && !Near(direction, new(1, 0, 0)) || sections.Any(s => !Near(s.Rate, direction)))
            return null;
        var corners = counted ? ReadCounted(sections, min, max) : ReadOffsetChain(sections, direction);
        var lastOffset = Scale(direction, span);
        if (corners is null || !MatchesBounds(corners, lastOffset, min, max))
            return null;

        var pathPoints = corners.Select(frame.ToModelPoint).ToArray();
        if (pathPoints.Length == 2 && pathPoints[0] == pathPoints[1])
            return null;
        double centreRadius = radius + diameter / 2;
        var path = pathPoints.Length == 2 ? new ModelReinforcementPath(pathPoints, []) :
            radius > 0 && double.IsFinite(centreRadius) ? ReinforcementBendPath.CreatePlainPolyline(pathPoints, centreRadius) : null;
        if (path is null) return null;
        var offsetFrame = frame with { Origin = default };
        var last = offsetFrame.ToModelPoint(lastOffset);
        var firstStep = offsetFrame.ToModelPoint(Scale(direction, step));
        if (!Finite(firstStep) || pathPoints.Any(point => !Finite(point) || !Finite(Add(point, last))))
            return null;
        return new(grade, size, diameter, path, new(count, default, firstStep, firstStep, last));
    }

    private static ModelVector3D[]? ReadCounted(List<FaceSection> sections, ModelVector3D min, ModelVector3D max)
    {
        if (!(max.Z - min.Z > Tolerance)) return null;
        ModelVector3D[]? shape = null;
        var vertical = sections.Where(s => Near(s.First.Y, s.Last.Y));
        if (Near(min.Y, max.Y))
        {
            foreach (var face in vertical)
            {
                double startTrim = min.Z - face.First.Z;
                if (startTrim < -Tolerance || !Near(startTrim, face.Last.Z - max.Z)) continue;
                if (shape is not null) return null;
                shape = [min, new(min.X, min.Y, max.Z)];
            }
            return shape;
        }

        foreach (var leg in vertical)
        {
            foreach (var incline in sections)
            {
                if (!Near(leg.Last, incline.First) || Near(incline.First.Y, incline.Last.Y) ||
                    Subtract(incline.Last, incline.First).Unit() is not { } ray)
                    continue;
                bool risesTowardMinY = ray.Y < 0;
                var first = new ModelVector3D(min.X, risesTowardMinY ? max.Y : min.Y, min.Z);
                var last = new ModelVector3D(min.X, risesTowardMinY ? min.Y : max.Y, max.Z);
                var normal = new ModelVector3D(0, ray.Z, -ray.Y);
                var tail = Subtract(last, incline.Last);
                double turnZ = last.Z + (first.Y - last.Y) * ray.Z / ray.Y;
                if (first.Z < leg.First.Z - Tolerance || tail.Dot(ray) > Tolerance ||
                    !Near(first.Y - leg.First.Y, tail.Dot(normal)) ||
                    !(turnZ > min.Z + Tolerance && turnZ < max.Z - Tolerance))
                    continue;
                if (shape is not null) return null;
                shape = [first, new(min.X, first.Y, turnZ), last];
            }
        }
        return shape;
    }

    private static ModelVector3D[]? ReadOffsetChain(List<FaceSection> sections, ModelVector3D direction)
    {
        for (int i = 0; i + 1 < sections.Count; i++)
        {
            var a = sections[i];
            var b = sections[i + 1];
            if (i == 0 && (Near(a.First, b.First) || Near(a.First, b.Last)))
                sections[i] = a = a with { First = a.Last, Last = a.First };
            if (Near(a.Last, b.Last))
                sections[i + 1] = b = b with { First = b.Last, Last = b.First };
            if (!Near(a.Last, b.First) || Near(a.First, b.Last)) return null;
        }
        if (Near(sections[0].First, sections[^1].Last)) return null;

        var vertices = new ModelVector3D[sections.Count + 1];
        for (int i = 0; i < sections.Count; i++)
        {
            var face = sections[i];
            double offset = face.Placement.Reversed ? -face.Placement.Offset : face.Placement.Offset;
            var shift = Scale(Subtract(face.Normal, Scale(direction, face.Normal.X)), offset);
            sections[i] = face with { First = Add(face.First, shift), Last = Add(face.Last, shift) };
        }
        vertices[0] = sections[0].First;
        vertices[^1] = sections[^1].Last;
        for (int i = 1; i < sections.Count; i++)
        {
            var a = sections[i - 1];
            var b = sections[i];
            if (Subtract(a.Last, a.First).Unit() is not { } from ||
                Subtract(b.Last, b.First).Unit() is not { } to)
                return null;
            double determinant = CrossInSection(from, to);
            if (Math.Abs(determinant) <= Tolerance) return null;
            double length = CrossInSection(Subtract(b.First, a.First), to) / determinant;
            vertices[i] = Add(a.First, Scale(from, length));
        }
        return vertices;
    }

    private static FaceSection? ReadSection(IReadOnlyList<GeometryListPoint> points, ReinforcementLegFacePlacement placement,
        double minX, double maxX)
    {
        Span<ModelVector3D> vertices = stackalloc ModelVector3D[4];
        if (!ReinforcementContourSectionReader.TryReadQuadrilateral(points, vertices) ||
            Subtract(vertices[1], vertices[0]).Cross(Subtract(vertices[3], vertices[0])).Unit() is not { } normal)
            return null;

        Span<ModelVector3D> ends = stackalloc ModelVector3D[2];
        ModelVector3D rate = default;
        int hits = 0;
        for (int i = 0; i < vertices.Length; i++)
        {
            var a = vertices[i];
            var b = vertices[(i + 1) % vertices.Length];
            if (a.X > b.X) (a, b) = (b, a);
            if (a.X > minX + Tolerance || b.X < maxX - Tolerance) continue;
            var edge = Scale(Subtract(b, a), 1 / (b.X - a.X));
            if (hits == 2 || !Finite(edge) || hits > 0 && !Near(edge, rate)) return null;
            ends[hits++] = Add(a, Scale(edge, minX - a.X));
            rate = edge;
        }
        if (hits != 2 || Near(ends[0], ends[1])) return null;
        return ends[0].Z <= ends[1].Z ? new(ends[0], ends[1], rate, normal, placement) :
            new(ends[1], ends[0], rate, normal, placement);
    }

    private static bool MatchesBounds(ModelVector3D[] points, ModelVector3D shift, ModelVector3D min, ModelVector3D max) =>
        Near(points[0].X, min.X) && Near(points[0].X + shift.X, max.X) &&
        Near(points.Min(point => point.Y) + Math.Min(0, shift.Y), min.Y) &&
        Near(points.Max(point => point.Y) + Math.Max(0, shift.Y), max.Y) &&
        Near(points.Min(point => point.Z) + Math.Min(0, shift.Z), min.Z) &&
        Near(points.Max(point => point.Z) + Math.Max(0, shift.Z), max.Z);

    private static bool Near(double a, double b) => Math.Abs(a - b) <= Tolerance;
    private static bool Near(ModelVector3D a, ModelVector3D b) => Near(a.X, b.X) && Near(a.Y, b.Y) && Near(a.Z, b.Z);
    private static bool Finite(ModelVector3D v) => double.IsFinite(v.X) && double.IsFinite(v.Y) && double.IsFinite(v.Z);
    private static double CrossInSection(ModelVector3D a, ModelVector3D b) => a.Y * b.Z - a.Z * b.Y;
    private static ModelVector3D Add(ModelVector3D a, ModelVector3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    private static ModelVector3D Subtract(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    private static ModelVector3D Scale(ModelVector3D v, double scale) => new(v.X * scale, v.Y * scale, v.Z * scale);

    private readonly record struct FaceSection(ModelVector3D First, ModelVector3D Last,
        ModelVector3D Rate, ModelVector3D Normal, ReinforcementLegFacePlacement Placement);
}
