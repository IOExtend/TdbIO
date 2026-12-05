namespace TdbIO.Internal;

internal static class GeneratedReinforcementHookedStirrupReader
{
    private const double Tolerance = 1e-6;

    internal static ModelReinforcementBarGeometry? Read(ModelGeneratedReinforcementGroup group, ReinforcementCatalog? catalog,
        ProfileCatalogDocument? profileCatalog)
    {
        if (catalog is null || group is not
            {
                StoredBounds: { } bounds, StoredPlaneOperationCount: 0, Members.Count: >= 2 and var count,
                Source:
                {
                    StoredPlaneOperationCount: 0, Splices.Count: 0,
                    StoredSubtype9Definition:
                    {
                        StoredFrame: { } frame,
                        Attributes: { Text12: { } grade, Text16: { } size, Field24: > 0 and var bendRadius },
                        Elements12: [{ Points: { Count: >= 2 } guide, StoredSettings:
                            { Field20: 1, Field24: 1, RequestedBarCount: null, Values: [>= 0, >= 0, > 0 and var pitch] } }],
                    } definition,
                } source,
            } || !catalog.TryGetActualDiameter(grade, size, out double diameter) ||
            !Near(frame.AxisX.Dot(frame.AxisY), 0) || !double.IsFinite(bendRadius) || !Finite(bounds.Min) || !Finite(bounds.Max) ||
            !double.IsFinite(pitch))
            return null;

        double overlap = diameter + 1;
        if (FindGuideSegment(guide, bounds, count, pitch, overlap) is not { } segment)
            return null;

        var (min, max) = segment.Bounds;
        double span = max.X - min.X;
        double firstHook = min.X - overlap;
        if (FindHook(source, frame, segment, firstHook, max.X) is not
                ({ AngleDegrees: 135, InnerRadius: > 0 and var hookRadius, StraightLength: > 0 and var hookLength, Field48: null }, var hookZ) ||
            ReadRectangle(definition.Elements8, segment.Frame, firstHook, max.X,
                min.Y - diameter / 2, max.Y + diameter / 2) is not { } rectangle ||
            !Near(segment.Start.Y, rectangle.MinY) || !Near(segment.Start.Z, rectangle.MinZ) ||
            !HasDisjointSurfaces(source, frame, segment.Frame, firstHook, max.X, profileCatalog))
            return null;

        double cover = min.Y - rectangle.MinY;
        double lowerZ = rectangle.MinZ + cover;
        double upperZ = rectangle.MaxZ - cover;
        bool hookAtTop = Near(hookZ, rectangle.MaxZ);
        bool hasStartHook = Near(min.Z, lowerZ);
        if (!(cover >= diameter / 2) || !Near(cover, rectangle.MaxY - max.Y) ||
            !Near(max.Z, upperZ) || !(upperZ > lowerZ && max.Y > min.Y) ||
            (!hookAtTop && !Near(hookZ, rectangle.MinZ)) ||
            (!hasStartHook && (hookAtTop || !(min.Z >= rectangle.MinZ && min.Z < lowerZ - Tolerance))))
            return null;

        ModelVector3D[] corners = hookAtTop
            ?
        [
            ToWorld(new(min.X, min.Y, upperZ)),
            ToWorld(new(min.X, min.Y, lowerZ)),
            ToWorld(new(min.X, max.Y, lowerZ)),
            ToWorld(new(min.X, max.Y, upperZ)),
            ToWorld(new(firstHook, min.Y, upperZ)),
        ]
            : hasStartHook ?
        [
            ToWorld(new(min.X, min.Y, lowerZ)),
            ToWorld(new(min.X, max.Y, lowerZ)),
            ToWorld(new(min.X, max.Y, upperZ)),
            ToWorld(new(min.X, min.Y, upperZ)),
            ToWorld(new(firstHook, min.Y, lowerZ)),
        ]
            :
        [
            ToWorld(new(min.X, max.Y, min.Z)),
            ToWorld(new(min.X, max.Y, upperZ)),
            ToWorld(new(min.X, min.Y, upperZ)),
            ToWorld(new(min.X, min.Y, lowerZ)),
            ToWorld(new(firstHook, max.Y, lowerZ)),
        ];

        var worldAxis = (frame with { Origin = default }).ToModelPoint(segment.Frame.AxisX);
        double radius = bendRadius + diameter / 2;
        double hookCenterRadius = hookRadius + diameter / 2;
        if (!double.IsFinite(radius) || !double.IsFinite(hookCenterRadius) || !double.IsFinite(hookLength) ||
            corners.Any(point => !Finite(point)) || worldAxis.Unit() is not { } axis ||
            ReinforcementBendPath.CreateHookedStirrup(corners, axis, radius, hookCenterRadius,
                hookLength, hasStartHook) is not { } path)
            return null;

        var step = Along(worldAxis, pitch);
        var last = Along(worldAxis, span);
        if (!Finite(step) || !Finite(last)) return null;
        return new(grade, size, diameter, path, new(count, default, step, step, last));

        ModelVector3D ToWorld(ModelVector3D point) => frame.ToModelPoint(segment.Frame.ToModelPoint(point));
    }

    private static GuideSegment? FindGuideSegment(IReadOnlyList<GeometryListPoint> guide,
        ReinforcementGroupBounds bounds, int count, double pitch, double overlap)
    {
        GuideSegment? match = null;
        for (int i = 1; i < guide.Count; i++)
        {
            var previous = guide[i - 1];
            var current = guide[i];
            if (!ReinforcementContourSectionReader.IsStraightVertex(previous) ||
                !ReinforcementContourSectionReader.IsStraightVertex(current))
                continue;
            var a = previous.Position;
            var b = current.Position;
            if (!Near(a.Z, b.Z) || !(b.X > a.X) ||
                new ModelVector3D(b.X - a.X, b.Y - a.Y, 0).Unit() is not { } axis)
                continue;
            bool aligned = Near(a.Y, b.Y);
            var sectionFrame = aligned
                ? new ModelReinforcementFrame(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1))
                : new ModelReinforcementFrame(a, axis, new(-axis.Y, axis.X, 0), new(0, 0, 1));
            var projected = aligned ? bounds : ResolveSectionBounds(bounds, sectionFrame);
            if (projected is not { } sectionBounds)
                continue;
            var start = ToLocal(sectionFrame, a);
            var end = ToLocal(sectionFrame, b);
            var (min, max) = sectionBounds;
            double span = max.X - min.X;
            if (!(start.X <= min.X - overlap && max.X <= end.X) ||
                !(span > pitch * (count - 2) + Tolerance && span <= pitch * (count - 1) + Tolerance))
                continue;
            if (match is not null) return null;
            match = new(start, end, sectionFrame, sectionBounds);
        }
        return match;
    }

    private static ReinforcementGroupBounds? ResolveSectionBounds(ReinforcementGroupBounds bounds, ModelReinforcementFrame frame)
    {
        var (min, max) = bounds;
        double x = Math.Abs(frame.AxisX.X), y = Math.Abs(frame.AxisX.Y);
        double determinant = x * x - y * y;
        if (Math.Abs(determinant) <= Tolerance) return null;

        // The saved box encloses the unshifted rectangular body in the source frame.
        double dx = max.X - min.X, dy = max.Y - min.Y;
        double length = (x * dx - y * dy) / determinant;
        double width = (x * dy - y * dx) / determinant;
        if (!(length > Tolerance && width > Tolerance) || !double.IsFinite(length) || !double.IsFinite(width))
            return null;
        var center = ToLocal(frame, new(min.X + dx / 2, min.Y + dy / 2, frame.Origin.Z));
        return new(new(center.X - length / 2, center.Y - width / 2, min.Z - frame.Origin.Z),
            new(center.X + length / 2, center.Y + width / 2, max.Z - frame.Origin.Z));
    }

    private static (RebarEndDetailHookSettings Settings, double Z)? FindHook(ModelReinforcement source, ModelReinforcementFrame frame,
        GuideSegment segment, double first, double last)
    {
        if (source.RebarModifiers.Count != source.ModifierIds.Count) return null;
        (RebarEndDetailHookSettings, double)? match = null;
        foreach (var modifier in source.RebarModifiers)
        {
            if (modifier.ModelLine is not [var start, var end]) return null;
            var a = ToLocal(segment.Frame, ToLocal(frame, start));
            var b = ToLocal(segment.Frame, ToLocal(frame, end));
            if (a.X > b.X) (a, b) = (b, a);
            if (b.X < first - Tolerance || a.X > last + Tolerance) continue;
            if (match is not null || !modifier.HasSupportedHookLayout ||
                !Near(a, segment.Start with { Z = a.Z }) || !Near(b, segment.End with { Z = a.Z }) ||
                modifier.StoredEndDetailHookSettings is not { } hook)
                return null;
            match = (hook, a.Z);
        }
        return match;
    }

    private static bool HasDisjointSurfaces(ModelReinforcement source, ModelReinforcementFrame frame, ModelReinforcementFrame sectionFrame,
        double first, double last, ProfileCatalogDocument? catalog)
    {
        if (source.LegSurfaces.Count != source.LegSurfaceIds.Count) return false;
        foreach (var surface in source.LegSurfaces)
        {
            var contours = surface.ResolveContours(catalog);
            if (contours.Count == 0) return false;
            foreach (var contour in contours)
            {
                var bounds = contour.OuterBoundary.Select(point => ToLocal(sectionFrame, ToLocal(frame, point)).X).ToArray();
                if (bounds.Length == 0 || bounds.Any(x => !double.IsFinite(x)) ||
                    bounds.Max() >= first - Tolerance && bounds.Min() <= last + Tolerance)
                    return false;
            }
        }
        return true;
    }

    private static Rectangle? ReadRectangle(IReadOnlyList<ReinforcementSubtype9Element> faces, ModelReinforcementFrame frame,
        double first, double last, double minBarY, double maxBarY)
    {
        Span<(ModelVector3D Low, ModelVector3D High, bool FixedY)> sides = stackalloc (ModelVector3D, ModelVector3D, bool)[4];
        var adjacentFaces = new List<GeometryListPoint[]>();
        int count = 0;
        foreach (var face in faces)
        {
            if (face.Points is not { Count: >= 4 } stored) return null;
            var points = stored.Select(p => p with { Position = ToLocal(frame, p.Position) }).ToArray();
            if (points.Any(p => !Finite(p.Position))) return null;
            if (points.Max(p => p.Position.X) <= first + Tolerance || points.Min(p => p.Position.X) >= last - Tolerance)
                continue;
            if (face.LegFacePlacement is not { Layer: 1, Offset: 0, Reversed: false } ||
                points.Any(p => !ReinforcementContourSectionReader.IsStraightVertex(p)))
                return null;

            if (ReadSide(points, first, last) is { } side)
            {
                if (count == sides.Length) return null;
                sides[count++] = side;
            }
            else
                adjacentFaces.Add(points);
        }
        if (count != 4) return null;

        double minY = double.PositiveInfinity, minZ = double.PositiveInfinity;
        double maxY = double.NegativeInfinity, maxZ = double.NegativeInfinity;
        foreach (var (low, high, _) in sides)
        {
            minY = Math.Min(minY, low.Y);
            maxY = Math.Max(maxY, high.Y);
            minZ = Math.Min(minZ, low.Z);
            maxZ = Math.Max(maxZ, high.Z);
        }
        if (!(maxY - minY > Tolerance && maxZ - minZ > Tolerance)) return null;

        int found = 0;
        foreach (var (low, high, fixedY) in sides)
        {
            if (fixedY && Near(low.Z, minZ) && Near(high.Z, maxZ))
            {
                if (Near(low.Y, minY)) found |= 1;
                if (Near(low.Y, maxY)) found |= 2;
            }
            if (!fixedY && Near(low.Y, minY) && Near(high.Y, maxY))
            {
                if (Near(low.Z, minZ)) found |= 4;
                if (Near(low.Z, maxZ)) found |= 8;
            }
        }
        if (found != 15) return null;
        foreach (var face in adjacentFaces)
        {
            if (!face.All(p => Near(p.Position.Z, minZ)) && !face.All(p => Near(p.Position.Z, maxZ)) &&
                !IsOutsideBarWidth(face, first, last, minBarY, maxBarY))
                return null;
        }
        return new(minY, maxY, minZ, maxZ);
    }

    private static (ModelVector3D Low, ModelVector3D High, bool FixedY)? ReadSide(
        IReadOnlyList<GeometryListPoint> points, double first, double last)
    {
        var origin = points[0].Position;
        bool fixedY = points.All(p => Near(p.Position.Y, origin.Y));
        bool fixedZ = points.All(p => Near(p.Position.Z, origin.Z));
        if (fixedY == fixedZ || points.Any(p => p.Position.X > first + Tolerance && p.Position.X < last - Tolerance) ||
            GeneratedReinforcementUPathReader.ReadSection(points, first, last, fixedY) is not { } section ||
            !Near(section.LowerFirst.Y, section.LowerLast.Y) || !Near(section.LowerFirst.Z, section.LowerLast.Z) ||
            !Near(section.UpperFirst.Y, section.UpperLast.Y) || !Near(section.UpperFirst.Z, section.UpperLast.Z))
            return null;
        return (section.LowerFirst, section.UpperFirst, fixedY);
    }

    private static bool IsOutsideBarWidth(IReadOnlyList<GeometryListPoint> points, double first, double last,
        double minBarY, double maxBarY)
    {
        // Adjacent guide segments can overlap in station without entering the covered rectangle.
        double min = double.PositiveInfinity, max = double.NegativeInfinity;
        for (int i = 0; i < points.Count; i++)
        {
            var a = points[i].Position;
            var b = points[(i + 1) % points.Count].Position;
            if (a.X > b.X) (a, b) = (b, a);
            if (b.X < first || a.X > last) continue;
            double startY = a.Y, endY = b.Y;
            if (a.X < first)
                startY = a.Y + (b.Y - a.Y) * ((first - a.X) / (b.X - a.X));
            if (b.X > last)
                endY = a.Y + (b.Y - a.Y) * ((last - a.X) / (b.X - a.X));
            min = Math.Min(min, Math.Min(startY, endY));
            max = Math.Max(max, Math.Max(startY, endY));
        }
        return double.IsFinite(min) && double.IsFinite(max) && (max < minBarY - Tolerance || min > maxBarY + Tolerance);
    }

    private static ModelVector3D ToLocal(ModelReinforcementFrame frame, ModelVector3D point)
    {
        var delta = new ModelVector3D(point.X - frame.Origin.X, point.Y - frame.Origin.Y, point.Z - frame.Origin.Z);
        return new(delta.Dot(frame.AxisX), delta.Dot(frame.AxisY), delta.Dot(frame.AxisZ));
    }

    private static ModelVector3D Along(ModelVector3D axis, double length) => new(axis.X * length, axis.Y * length, axis.Z * length);
    private static bool Near(double a, double b) => Math.Abs(a - b) <= Tolerance;
    private static bool Near(ModelVector3D a, ModelVector3D b) => Near(a.X, b.X) && Near(a.Y, b.Y) && Near(a.Z, b.Z);
    private static bool Finite(ModelVector3D point) =>
        double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z);

    private readonly record struct Rectangle(double MinY, double MaxY, double MinZ, double MaxZ);
    private readonly record struct GuideSegment(ModelVector3D Start, ModelVector3D End,
        ModelReinforcementFrame Frame, ReinforcementGroupBounds Bounds);
}
