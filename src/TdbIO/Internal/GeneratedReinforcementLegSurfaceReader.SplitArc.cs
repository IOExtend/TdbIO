namespace TdbIO.Internal;

internal static partial class GeneratedReinforcementLegSurfaceReader
{
    internal static ModelReinforcementBarGeometry? ReadSplitArc(ModelGeneratedReinforcementGroup group,
        ReinforcementCatalog? catalog, ProfileCatalogDocument? profileCatalog)
    {
        if (catalog is null || !ValidGroup(group, out var bounds) || !IsCurved(bounds) || group.Source is not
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
                            Values: [> 0 and var inset, > 0 and var endInset, > 0 and var pitch]
                        } }]
                }
            } ||
            surfaces.Count != surfaceCount || modifiers.Count != modifierCount || modifiers.Count < 2 ||
            !catalog.TryGetActualDiameter(grade, size, out double diameter) || !Near(endInset - inset, diameter) ||
            !Near(frame.AxisX.Dot(frame.AxisY), 0) || !Close(frame.AxisZ, new(0, 0, 1)) ||
            !ReinforcementContourSectionReader.IsStraightVertex(g0) || !ReinforcementContourSectionReader.IsStraightVertex(g1))
            return null;

        var (min, max) = bounds;
        int count = group.Members.Count;
        var first = g0.Position;
        var last = g1.Position;
        if (!Finite(first) || !Finite(last) || !Near(first.X, last.X) || !Near(first.Y, last.Y) ||
            !Near(min.Z, first.Z + inset) || !Near(max.Z - min.Z, (count - 1) * 2 * pitch) ||
            !(max.Z + endInset <= last.Z + Tolerance))
            return null;

        var curved = surfaces.Where(surface => surface.ParentPart?.PolybeamPath is not null).ToArray();
        if (curved is not [{ LayerNumber: 3, ParentPart: { } parent } a, { LayerNumber: 3 } b] ||
            b.ParentPart != parent || parent.ResolveRectangularPolybeamGeometry() is not { HasEndFitting: true } wall ||
            parent.PlaneOperations is not [{ IsFitting: true } fitting] || !Near(fitting.Normal.Z, 0))
            return null;

        var basis = new WallFrame(frame, AlongX: false);
        var center = basis.ToLocal(wall.BottomCenter);
        if (!Near(center.Z, first.Z))
            return null;

        double radialCover = endInset + diameter;
        if (!(wall.OuterBoundary.Radius - wall.InnerBoundary.Radius > 2 * radialCover))
            return null;

        foreach (var surface in surfaces)
        {
            if (surface == a || surface == b) continue;
            if (surface.ResolvePlanarContour(profileCatalog) is not { } planar ||
                planar.OuterBoundary.Any(point => !(basis.ToLocal(point).Y > max.Y + inset)))
                return null;
        }

        var outer = ResolveSide(wall.OuterBoundary, wall.OuterBoundary.Radius - radialCover, 1);
        var inner = ResolveSide(wall.InnerBoundary, wall.InnerBoundary.Radius + radialCover, -1);
        if ((outer is null) == (inner is null))
            return null;

        return new(grade, size, diameter, (outer ?? inner)!, new(count, Scale(frame.AxisZ, max.Z - min.Z)));

        ModelReinforcementPath? ResolveSide(ModelPolybeamBoundaryArc boundary, double radius, int sign)
        {
            if (ReadSplitArcFromBounds(frame, bounds, center, radius) is not { } path)
                return null;

            double firstAngle = AngleAt(path.Vertices[0]);
            double lastAngle = AngleAt(path.Vertices[1]);
            double endClearance = Subtract(path.Vertices[1], fitting.Origin).Dot(fitting.Normal);
            if (!(firstAngle > boundary.StartAngleRadians && lastAngle <= boundary.EndAngleRadians + Tolerance) ||
                !(endClearance > 0 && endClearance <= inset + Tolerance))
                return null;

            var matches = curved.Where(surface => surface.ResolveModelPick() is { } pick &&
                sign * Subtract(pick.Point, wall.BottomCenter).Dot(pick.Normal with { Z = 0 }) > 0).ToArray();
            if (matches is not [var surfaceSide])
                return null;
            var facets = surfaceSide.ResolveContours(profileCatalog);
            var crossed = facets.Where(facet => facet.OuterBoundary.Min(AngleAt) < lastAngle &&
                facet.OuterBoundary.Max(AngleAt) > firstAngle).ToArray();
            double low = path.Vertices[0].Z;
            double high = low + max.Z - min.Z;
            if (crossed.Length == 0 || crossed.Min(facet => facet.OuterBoundary.Min(AngleAt)) > firstAngle + Tolerance ||
                crossed.Max(facet => facet.OuterBoundary.Max(AngleAt)) < lastAngle - Tolerance ||
                crossed.Any(facet => facet is not { Holes.Count: 0, OuterBoundary.Count: 4 } ||
                    facet.OuterBoundary.Count(point => point.Z <= low - inset + Tolerance) != 2 ||
                    facet.OuterBoundary.Count(point => point.Z >= high + inset - Tolerance) != 2))
                return null;

            int splitters = modifiers.Count(modifier => modifier.StoredSplitterSettings is
                { LapLength: > 0 and var lap, StaggerTypeCode: 3, LapSideCode: 2, StaggerOffset: var stagger } &&
                double.IsFinite(stagger) && stagger > lap && modifier.ModelLine is [var u, var v] &&
                Near(u.X, v.X) && Near(u.Y, v.Y) && Math.Min(u.Z, v.Z) <= low + Tolerance &&
                Math.Max(u.Z, v.Z) >= high - Tolerance && AngleAt(u) < firstAngle &&
                facets.Any(facet => AngleAt(u) >= facet.OuterBoundary.Min(AngleAt) - Tolerance &&
                    AngleAt(u) <= facet.OuterBoundary.Max(AngleAt) + Tolerance &&
                    Near(Subtract(u, facet.OuterBoundary[0]).Dot(facet.Normal), 0)));
            return splitters == 1 ? path : null;
        }

        double AngleAt(ModelVector3D point)
        {
            var radial = Subtract(point, wall.BottomCenter);
            return Math.Atan2(wall.ReferenceRadial.Cross(radial).Z, wall.ReferenceRadial.Dot(radial));
        }
    }

    internal static ModelReinforcementPath? ReadSplitArcFromBounds(ModelReinforcementFrame frame,
        ReinforcementGroupBounds bounds, ModelVector3D center, double radius)
    {
        var (min, max) = bounds;
        if (!(max.X < center.X && max.Y < center.Y) || !(radius > 0))
            return null;

        var a = new ModelVector3D(min.X - center.X, max.Y - center.Y, 0);
        var b = new ModelVector3D(max.X - center.X, min.Y - center.Y, 0);
        if (!Near(double.Hypot(a.X, a.Y), radius) || !Near(double.Hypot(b.X, b.Y), radius))
            return null;
        double sweep = Math.Atan2(a.Cross(b).Z, a.Dot(b));
        if (!(sweep > Tolerance))
            return null;

        return new([frame.ToModelPoint(new(min.X, max.Y, min.Z)), frame.ToModelPoint(new(max.X, min.Y, min.Z))],
            [new(0, frame.ToModelPoint(center with { Z = min.Z }), frame.AxisZ, radius, sweep)]);
    }
}
