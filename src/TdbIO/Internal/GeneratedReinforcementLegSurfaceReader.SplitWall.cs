namespace TdbIO.Internal;

internal static partial class GeneratedReinforcementLegSurfaceReader
{
    internal static ModelReinforcementBarGeometry? ReadSplitWall(ModelGeneratedReinforcementGroup group,
        ReinforcementCatalog? catalog, ProfileCatalogDocument? profileCatalog)
    {
        if (catalog is null || group is not
            {
                StoredPlaneOperationCount: 0, StoredBounds: { } bounds, Members.Count: >= 2 and var count,
                Source:
                {
                    Splices.Count: 0, StoredPlaneOperationCount: 0, LegSurfaces: var surfaces,
                    LegSurfaceIds.Count: var surfaceCount, RebarModifiers: var modifiers, ModifierIds.Count: var modifierCount,
                    StoredSubtype9Definition:
                    {
                        StoredFrame: { } frame, Attributes: { Text12: { } grade, Text16: { } size },
                        Elements8.Count: 0,
                        Elements12: [{ Points: [var g0, var g1], StoredSettings:
                            {
                                Field20: 1, Field24: 1, RequestedBarCount: null,
                                Values: [> 0 and var inset, > 0 and var sideInset, > 0 and var pitch]
                            } }]
                    }
                }
            } ||
            surfaces.Count != surfaceCount || modifiers.Count != modifierCount || modifiers.Count < 2 ||
            !Near(frame.AxisX.Dot(frame.AxisY), 0) || !Finite(bounds.Min) || !Finite(bounds.Max) ||
            !catalog.TryGetActualDiameter(grade, size, out double diameter) || !Near(sideInset - inset, diameter) ||
            !ReinforcementContourSectionReader.IsStraightVertex(g0) || !ReinforcementContourSectionReader.IsStraightVertex(g1))
            return null;

        var start = g0.Position;
        var end = g1.Position;
        var (min, max) = bounds;
        double cover = inset - diameter / 2;
        double station = (min.Z - start.Z - inset) / pitch;
        if (!Finite(start) || !Finite(end) || !(cover > 0) || !Near(start.X, end.X) || !Near(start.Y, end.Y) ||
            !Near(min.X, max.X) || !(max.Y - min.Y > Tolerance) || !Near(max.Y + cover, end.Y) ||
            !Near(max.Z - min.Z, (count - 1) * pitch) || !(station >= -Tolerance) ||
            !Near(min.Z, start.Z + inset + Math.Round(station) * pitch) || !(max.Z + sideInset <= end.Z + Tolerance))
            return null;

        var basis = new WallFrame(frame, AlongX: false);
        var cap = surfaces.Where(surface => surface is { LayerNumber: 1, ParentPart: not null } &&
            surface.ResolveModelPick() is { } pick && Near(pick.Normal.Dot(frame.AxisY), 1) &&
            Near(basis.ToLocal(pick.Point).Y, end.Y)).Take(2).ToArray();
        if (cap is not [var terminal] ||
            terminal.ResolvePlanarContour(profileCatalog) is not { OuterBoundary.Count: 4, Holes.Count: 0 } capContour)
            return null;

        var corners = capContour.OuterBoundary.Select(basis.ToLocal).ToArray();
        double left = corners.Min(point => point.X), right = corners.Max(point => point.X);
        double low = corners.Min(point => point.Z);
        if (!(right - left > 2 * sideInset) || !(min.Z >= low - Tolerance) ||
            !Near(corners.Max(point => point.Z), end.Z) || !Near((left + right) / 2, end.X) ||
            (!Near(min.X, left + sideInset) && !Near(min.X, right - sideInset)) ||
            corners.Any(point => !Near(point.Y, end.Y) || (!Near(point.X, left) && !Near(point.X, right)) ||
                (!Near(point.Z, low) && !Near(point.Z, end.Z))) ||
            !HasTerminalSplitters(modifiers, basis, bounds, left, right, end.Y))
            return null;

        var walls = surfaces.Where(surface => surface.LayerNumber == 2 && surface.ParentPart == terminal.ParentPart).ToArray();
        if (walls.Length != 2 ||
            !MatchesSteppedWall(walls, basis, bounds, left, -1, inset, cover, profileCatalog) ||
            !MatchesSteppedWall(walls, basis, bounds, right, 1, inset, cover, profileCatalog))
            return null;

        foreach (var surface in surfaces)
        {
            if (surface == terminal || walls.Contains(surface))
                continue;
            var contours = surface.ResolveContours(profileCatalog);
            if (contours.Count == 0 ||
                contours.Any(contour => contour.OuterBoundary.Any(point => !(basis.ToLocal(point).Y < min.Y - inset))))
                return null;
        }

        var path = new ModelReinforcementPath([frame.ToModelPoint(min), frame.ToModelPoint(new(min.X, max.Y, min.Z))], []);
        var z = frame.AxisZ;
        double span = max.Z - min.Z;
        return new(grade, size, diameter, path, new(count, new(z.X * span, z.Y * span, z.Z * span)));
    }

    private static bool HasTerminalSplitters(IReadOnlyList<ModelRebarModifier> modifiers, WallFrame basis,
        ReinforcementGroupBounds bounds, double left, double right, double terminal)
    {
        double leftLap = 0, rightLap = 0;
        foreach (var modifier in modifiers)
        {
            if (modifier.StoredSplitterSettings is not { LapLength: > 0 and var lap } settings ||
                !double.IsFinite(lap) || modifier.ModelLine is not [var a, var b])
                return false;

            var first = basis.ToLocal(a);
            var last = basis.ToLocal(b);
            if (!Finite(first) || !Finite(last) || !Near(first.X, last.X) || !Near(first.Y, last.Y))
                return false;
            if (first.Y + lap < bounds.Min.Y - Tolerance)
                continue;
            if (!Near(first.Y, terminal) || settings.StaggerTypeCode != 0 || lap >= bounds.Max.Y - bounds.Min.Y ||
                Math.Min(first.Z, last.Z) > bounds.Min.Z + Tolerance ||
                Math.Max(first.Z, last.Z) < bounds.Max.Z - Tolerance)
                return false;
            if (Near(first.X, left) && settings.LapSideCode == 1 && leftLap == 0)
                leftLap = lap;
            else if (Near(first.X, right) && settings.LapSideCode == 0 && rightLap == 0)
                rightLap = lap;
            else
                return false;
        }
        return leftLap > 0 && Near(leftLap, rightLap);
    }

    private static bool MatchesSteppedWall(IReadOnlyList<ModelRebarLegSurface> walls, WallFrame basis,
        ReinforcementGroupBounds bounds, double side, int sign, double inset, double cover, ProfileCatalogDocument? profileCatalog)
    {
        var candidates = walls.Where(wall => wall.ResolveModelPick() is { } pick &&
            Near(pick.Normal.Dot(basis.Frame.AxisX), sign) && Near(basis.ToLocal(pick.Point).X, side)).ToArray();
        if (candidates is not [var wall] ||
            wall.ResolvePlanarContour(profileCatalog) is not { Holes.Count: 0 } contour)
            return false;
        var points = contour.OuterBoundary.Select(basis.ToLocal).ToArray();
        if (points.Any(point => !Finite(point) || !Near(point.X, side)))
            return false;

        double near = bounds.Min.Y - cover, far = bounds.Max.Y + cover;
        double first = bounds.Min.Z + inset, last = bounds.Max.Z + inset;
        var section = points.Select(point => new ModelVector3D(point.Z, 0, point.Y)).ToArray();
        if (SectionAt(section, first) is not { } a || SectionAt(section, last) is not { } b ||
            !Near(a.Bottom, near) || !Near(b.Bottom, near) || !Near(a.Top, far) || !Near(b.Top, far) ||
            !HasLinearBounds(section, first, last, a, b))
            return false;

        // The clearance band of the first station reaches the step at the start of the upper wall.
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            var q = points[(i + 1) % points.Length];
            if (Near(p.Z, q.Z) && p.Z > bounds.Min.Z && p.Z < first &&
                Near(Math.Max(p.Y, q.Y), near) && Math.Min(p.Y, q.Y) < near - Tolerance)
                return true;
        }
        return false;
    }
}
