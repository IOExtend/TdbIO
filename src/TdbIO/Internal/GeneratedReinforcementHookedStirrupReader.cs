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

        var (min, max) = bounds;
        double span = max.X - min.X;
        if (!(span > pitch * (count - 2) + Tolerance && span <= pitch * (count - 1) + Tolerance))
            return null;

        double firstHook = min.X - diameter - 1;
        if (FindGuideSegment(guide, firstHook, max.X) is not { } segment ||
            FindHook(source, frame, segment, firstHook, max.X) is not
                ({ AngleDegrees: 135, InnerRadius: > 0 and var hookRadius, StraightLength: > 0 and var hookLength, Field48: null }, var hookZ) ||
            ReadRectangle(definition.Elements8, firstHook, max.X) is not { } rectangle ||
            !Near(segment.Start.Y, rectangle.MinY) || !Near(segment.Start.Z, rectangle.MinZ) ||
            !HasDisjointSurfaces(source, frame, firstHook, max.X, profileCatalog))
            return null;

        double cover = min.Y - rectangle.MinY;
        double lowerZ = rectangle.MinZ + cover;
        double upperZ = rectangle.MaxZ - cover;
        bool hasStartHook = Near(hookZ, rectangle.MaxZ);
        if (!(cover >= diameter / 2) || !Near(cover, rectangle.MaxY - max.Y) ||
            !Near(max.Z, upperZ) || !(upperZ > lowerZ && max.Y > min.Y) ||
            (hasStartHook ? !Near(min.Z, lowerZ) :
                !Near(hookZ, rectangle.MinZ) || !(min.Z >= rectangle.MinZ && min.Z < lowerZ - Tolerance)))
            return null;

        ModelVector3D[] corners = hasStartHook
        ?
        [
            frame.ToModelPoint(new(min.X, min.Y, upperZ)),
            frame.ToModelPoint(new(min.X, min.Y, lowerZ)),
            frame.ToModelPoint(new(min.X, max.Y, lowerZ)),
            frame.ToModelPoint(new(min.X, max.Y, upperZ)),
            frame.ToModelPoint(new(firstHook, min.Y, upperZ)),
        ]
        :
        [
            frame.ToModelPoint(new(min.X, max.Y, min.Z)),
            frame.ToModelPoint(new(min.X, max.Y, upperZ)),
            frame.ToModelPoint(new(min.X, min.Y, upperZ)),
            frame.ToModelPoint(new(min.X, min.Y, lowerZ)),
            frame.ToModelPoint(new(firstHook, max.Y, lowerZ)),
        ];
        double radius = bendRadius + diameter / 2;
        double hookCenterRadius = hookRadius + diameter / 2;
        if (!double.IsFinite(radius) || !double.IsFinite(hookCenterRadius) || !double.IsFinite(hookLength) ||
            corners.Any(point => !Finite(point)) ||
            ReinforcementBendPath.CreateHookedStirrup(corners, frame.AxisX, radius, hookCenterRadius,
                hookLength, hasStartHook) is not { } path)
            return null;

        var step = Along(frame.AxisX, pitch);
        var last = Along(frame.AxisX, span);
        if (!Finite(step) || !Finite(last)) return null;
        return new(grade, size, diameter, path, new(count, default, step, step, last));
    }

    private static (ModelVector3D Start, ModelVector3D End)? FindGuideSegment(IReadOnlyList<GeometryListPoint> guide,
        double first, double last)
    {
        (ModelVector3D, ModelVector3D)? match = null;
        for (int i = 1; i < guide.Count; i++)
        {
            var previous = guide[i - 1];
            var current = guide[i];
            if (!ReinforcementContourSectionReader.IsStraightVertex(previous) ||
                !ReinforcementContourSectionReader.IsStraightVertex(current))
                continue;
            var a = previous.Position;
            var b = current.Position;
            if (!(a.X <= first && last <= b.X) || !Near(a.Y, b.Y) || !Near(a.Z, b.Z))
                continue;
            if (match is not null) return null;
            match = (a, b);
        }
        return match;
    }

    private static (RebarEndDetailHookSettings Settings, double Z)? FindHook(ModelReinforcement source, ModelReinforcementFrame frame,
        (ModelVector3D Start, ModelVector3D End) segment, double first, double last)
    {
        if (source.RebarModifiers.Count != source.ModifierIds.Count) return null;
        (RebarEndDetailHookSettings, double)? match = null;
        foreach (var modifier in source.RebarModifiers)
        {
            if (modifier.ModelLine is not [var start, var end]) return null;
            var a = ToLocal(frame, start);
            var b = ToLocal(frame, end);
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

    private static bool HasDisjointSurfaces(ModelReinforcement source, ModelReinforcementFrame frame,
        double first, double last, ProfileCatalogDocument? catalog)
    {
        if (source.LegSurfaces.Count != source.LegSurfaceIds.Count) return false;
        foreach (var surface in source.LegSurfaces)
        {
            var contours = surface.ResolveContours(catalog);
            if (contours.Count == 0) return false;
            foreach (var contour in contours)
            {
                var bounds = contour.OuterBoundary.Select(point => ToLocal(frame, point).X).ToArray();
                if (bounds.Length == 0 || bounds.Any(x => !double.IsFinite(x)) ||
                    bounds.Max() >= first - Tolerance && bounds.Min() <= last + Tolerance)
                    return false;
            }
        }
        return true;
    }

    private static Rectangle? ReadRectangle(IReadOnlyList<ReinforcementSubtype9Element> faces, double first, double last)
    {
        Span<(ModelVector3D Low, ModelVector3D High, bool FixedY)> sides = stackalloc (ModelVector3D, ModelVector3D, bool)[4];
        int count = 0;
        foreach (var face in faces)
        {
            if (face.Points is not { Count: >= 4 } points || points.Any(p => !Finite(p.Position))) return null;
            if (points.Max(p => p.Position.X) <= first + Tolerance || points.Min(p => p.Position.X) >= last - Tolerance)
                continue;
            if (count == 4 || face.LegFacePlacement is not { Layer: 1, Offset: 0, Reversed: false } ||
                points.Any(p => !ReinforcementContourSectionReader.IsStraightVertex(p) ||
                    p.Position.X > first + Tolerance && p.Position.X < last - Tolerance))
                return null;

            var origin = points[0].Position;
            bool fixedY = points.All(p => Near(p.Position.Y, origin.Y));
            bool fixedZ = points.All(p => Near(p.Position.Z, origin.Z));
            if (fixedY == fixedZ || GeneratedReinforcementUPathReader.ReadSection(points, first, last, fixedY) is not { } section ||
                !Near(section.LowerFirst.Y, section.LowerLast.Y) || !Near(section.LowerFirst.Z, section.LowerLast.Z) ||
                !Near(section.UpperFirst.Y, section.UpperLast.Y) || !Near(section.UpperFirst.Z, section.UpperLast.Z))
                return null;
            sides[count++] = (section.LowerFirst, section.UpperFirst, fixedY);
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
        return found == 15 ? new(minY, maxY, minZ, maxZ) : null;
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
}
