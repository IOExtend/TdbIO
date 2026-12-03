namespace TdbIO.Internal;

internal static partial class GeneratedReinforcementLegSurfaceReader
{
    internal static ModelReinforcementBarGeometry? ReadSplitWall(ModelGeneratedReinforcementGroup group,
        ReinforcementCatalog? catalog, ProfileCatalogDocument? profileCatalog, bool staggered)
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
        double step = staggered ? 2 * pitch : pitch;
        double phase = staggered ? sideInset : inset;
        double station = (min.Z - start.Z - phase) / pitch;
        if (!Finite(start) || !Finite(end) || !(cover > 0) || !Near(start.X, end.X) || !Near(start.Y, end.Y) ||
            !Near(min.X, max.X) || !(max.Y - min.Y > Tolerance) || !Near(max.Y + cover, end.Y) ||
            !Near(max.Z - min.Z, (count - 1) * step) || !(station >= -Tolerance) ||
            !Near(min.Z, start.Z + phase + Math.Round(station) * pitch) || !(max.Z + sideInset <= end.Z + Tolerance))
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
        if (!(right - left > 2 * sideInset) || !(min.Z - (staggered ? inset : 0) >= low - Tolerance) ||
            !Near(corners.Max(point => point.Z), end.Z) || !Near((left + right) / 2, end.X) ||
            (!Near(min.X, left + sideInset) && !Near(min.X, right - sideInset)) ||
            corners.Any(point => !Near(point.Y, end.Y) || (!Near(point.X, left) && !Near(point.X, right)) ||
                (!Near(point.Z, low) && !Near(point.Z, end.Z))) ||
            ReadTerminalLap(modifiers, basis, bounds, left, right, end.Y, staggered) is not { } lap ||
            lap >= max.Y - min.Y)
            return null;

        var walls = surfaces.Where(surface => surface.LayerNumber == 2 && surface.ParentPart == terminal.ParentPart).ToArray();
        if (walls.Length != 2 ||
            !MatchesSplitWall(walls, basis, bounds, left, -1, inset, cover, staggered, profileCatalog) ||
            !MatchesSplitWall(walls, basis, bounds, right, 1, inset, cover, staggered, profileCatalog))
            return null;

        var remaining = surfaces.Where(surface => surface != terminal && !walls.Contains(surface)).ToArray();
        if (staggered && (remaining is not [{ LayerNumber: 3, ParentPart: { PolybeamPath: not null } parent },
                { LayerNumber: 3, ParentPart: { } other }] || parent != other))
            return null;

        foreach (var surface in remaining)
        {
            var contours = surface.ResolveContours(profileCatalog);
            if (contours.Count == 0 ||
                contours.Any(contour => contour.OuterBoundary.Any(point => !(basis.ToLocal(point).Y < min.Y - inset))))
                return null;

            if (staggered && !MatchesStaggeredSide(contours, modifiers, basis, bounds, inset))
                return null;
        }

        var path = new ModelReinforcementPath([frame.ToModelPoint(min), frame.ToModelPoint(new(min.X, max.Y, min.Z))], []);
        var z = frame.AxisZ;
        double span = max.Z - min.Z;
        return new(grade, size, diameter, path, new(count, new(z.X * span, z.Y * span, z.Z * span)));
    }

    private static double? ReadTerminalLap(IReadOnlyList<ModelRebarModifier> modifiers, WallFrame basis,
        ReinforcementGroupBounds bounds, double left, double right, double terminal, bool staggered)
    {
        double leftLap = 0, rightLap = 0;
        int staggeredCount = 0;
        foreach (var modifier in modifiers)
        {
            if (modifier.StoredSplitterSettings is not { LapLength: > 0 and var lap } settings ||
                !double.IsFinite(lap) || modifier.ModelLine is not [var a, var b])
                return null;

            var first = basis.ToLocal(a);
            var last = basis.ToLocal(b);
            if (!Finite(first) || !Finite(last) || !Near(first.X, last.X) || !Near(first.Y, last.Y))
                return null;
            if (first.Y + lap < bounds.Min.Y - Tolerance)
            {
                if (staggered)
                {
                    if (!IsStaggeredSplitter(settings) || Math.Min(first.Z, last.Z) > bounds.Min.Z + Tolerance ||
                        Math.Max(first.Z, last.Z) < bounds.Max.Z - Tolerance)
                        return null;
                    staggeredCount++;
                }
                continue;
            }
            if (!Near(first.Y, terminal) || settings.StaggerTypeCode != 0 ||
                Math.Min(first.Z, last.Z) > bounds.Min.Z + Tolerance ||
                Math.Max(first.Z, last.Z) < bounds.Max.Z - Tolerance)
                return null;
            if (Near(first.X, left) && settings.LapSideCode == 1 && leftLap == 0)
                leftLap = lap;
            else if (Near(first.X, right) && settings.LapSideCode == 0 && rightLap == 0)
                rightLap = lap;
            else
                return null;
        }
        return leftLap > 0 && Near(leftLap, rightLap) && (!staggered || staggeredCount == 2) ? leftLap : null;
    }

    private static bool MatchesSplitWall(IReadOnlyList<ModelRebarLegSurface> walls, WallFrame basis,
        ReinforcementGroupBounds bounds, double side, int sign, double inset, double cover, bool staggered,
        ProfileCatalogDocument? profileCatalog)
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
        double first = bounds.Min.Z + (staggered ? -inset : inset), last = bounds.Max.Z + inset;
        var section = points.Select(point => new ModelVector3D(point.Z, 0, point.Y)).ToArray();
        if (SectionAt(section, first) is not { } a || SectionAt(section, last) is not { } b ||
            !Near(a.Bottom, b.Bottom) || !Near(a.Top, far) || !Near(b.Top, far) ||
            !HasLinearBounds(section, first, last, a, b))
            return false;

        if (staggered)
            return a.Bottom < near - Tolerance;
        if (!Near(a.Bottom, near))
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

    private static bool IsStaggeredSplitter(RebarSplitterSettings settings) =>
        settings is { StaggerTypeCode: 3, LapSideCode: 2, LapLength: > 0 } &&
        double.IsFinite(settings.StaggerOffset) && settings.StaggerOffset > settings.LapLength;

    private static bool MatchesStaggeredSide(IReadOnlyList<ModelRebarLegSurfaceContour> contours,
        IReadOnlyList<ModelRebarModifier> modifiers, WallFrame basis, ReinforcementGroupBounds bounds, double inset)
    {
        if (contours.Any(contour => !SpansVerticalBand(contour, basis, bounds.Min.Z - inset, bounds.Max.Z + inset)))
            return false;

        int count = 0;
        foreach (var modifier in modifiers)
        {
            if (modifier.StoredSplitterSettings is not { } settings || !IsStaggeredSplitter(settings) ||
                modifier.ModelLine is not [var a, _])
                continue;
            if (contours.Any(contour => OnVerticalFacet(a, contour, basis)))
                count++;
        }
        return count == 1;
    }

    private static bool SpansVerticalBand(ModelRebarLegSurfaceContour contour, WallFrame basis, double first, double last)
    {
        if (contour is not { OuterBoundary.Count: 4, Holes.Count: 0 })
            return false;
        var vertices = contour.OuterBoundary.Select(basis.ToLocal).ToArray();
        var lower = vertices.Where(point => point.Z <= first + Tolerance).ToArray();
        var upper = vertices.Where(point => point.Z >= last - Tolerance).ToArray();
        return lower is [var a, var b] && upper is [var c, var d] &&
            ((SamePlanePoint(a, c) && SamePlanePoint(b, d)) || (SamePlanePoint(a, d) && SamePlanePoint(b, c)));

        static bool SamePlanePoint(ModelVector3D a, ModelVector3D b) => Near(a.X, b.X) && Near(a.Y, b.Y);
    }

    private static bool OnVerticalFacet(ModelVector3D point, ModelRebarLegSurfaceContour contour, WallFrame basis)
    {
        if (!Near(contour.Normal.Dot(basis.Frame.AxisZ), 0) ||
            !Near(Subtract(point, contour.OuterBoundary[0]).Dot(contour.Normal), 0))
            return false;
        var local = basis.ToLocal(point);
        var vertices = contour.OuterBoundary.Select(basis.ToLocal).ToArray();
        return local.X >= vertices.Min(p => p.X) - Tolerance && local.X <= vertices.Max(p => p.X) + Tolerance &&
            local.Y >= vertices.Min(p => p.Y) - Tolerance && local.Y <= vertices.Max(p => p.Y) + Tolerance;
    }
}
