namespace TdbIO.Internal;

internal static partial class GeneratedReinforcementLegSurfaceReader
{
    internal static ModelGeneratedReinforcementPaths? ReadJoinedSplitWall(ModelGeneratedReinforcementGroup group,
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
                            Values: [> 0 and var inset, > 0 and var sideInset, > 0 and var pitch]
                        } }]
                }
            } ||
            surfaces.Count != surfaceCount || modifiers.Count != modifierCount ||
            !catalog.TryGetActualDiameter(grade, size, out double diameter) || !Near(sideInset - inset, diameter) ||
            !Near(frame.AxisX.Dot(frame.AxisY), 0) || !Close(frame.AxisZ, new(0, 0, 1)) ||
            !ReinforcementContourSectionReader.IsStraightVertex(g0) || !ReinforcementContourSectionReader.IsStraightVertex(g1))
            return null;

        var (min, max) = bounds;
        var first = g0.Position;
        var last = g1.Position;
        var count = group.Members.Count;
        double station = (min.Z - first.Z - sideInset) / pitch;
        double cover = inset - diameter / 2;
        if (!Finite(first) || !Finite(last) || !Near(first.X, last.X) || !Near(first.Y, last.Y) ||
            !(cover > 0) || !(station >= -Tolerance) ||
            !Near(min.Z, first.Z + sideInset + Math.Round(station) * pitch) ||
            !Near(max.Z - min.Z, (count - 1) * 2 * pitch) || !(max.Z + sideInset <= last.Z + Tolerance))
            return null;

        var curves = surfaces.Where(surface => surface.ParentPart?.PolybeamPath is not null).ToArray();
        var planes = surfaces.Where(surface => surface.ParentPart?.PolybeamPath is null).ToArray();
        if (curves is not [{ LayerNumber: 3, ParentPart: { } curvedParent }, { LayerNumber: 3 } other] ||
            other.ParentPart != curvedParent || curvedParent.ResolveRectangularPolybeamGeometry() is not { } curved ||
            planes.Where(surface => surface.LayerNumber == 1).ToArray() is not [{ ParentPart: { } straight } cap] ||
            straight.PlaneOperations is not [{ IsFitting: true } jointPlane] ||
            planes.Length != 3 || planes.Any(surface => surface.ParentPart != straight))
            return null;

        var basis = new WallFrame(frame, AlongX: false);
        var center = basis.ToLocal(curved.BottomCenter);
        var arcEnd = new ModelVector3D(max.X, min.Y, min.Z);
        double layerInset = sideInset + diameter;
        if (!Near(center.Z, first.Z) || !(arcEnd.X < center.X && arcEnd.Y < center.Y) ||
            !(curved.OuterBoundary.Radius - curved.InnerBoundary.Radius > 2 * layerInset) ||
            cap.ResolvePlanarContour(profileCatalog) is not { OuterBoundary.Count: 4, Holes.Count: 0 } capFace ||
            !Near(capFace.Normal.Dot(frame.AxisY), 1))
            return null;

        var capCorners = capFace.OuterBoundary.Select(basis.ToLocal).ToArray();
        double left = capCorners.Min(point => point.X), right = capCorners.Max(point => point.X);
        double capLow = capCorners.Min(point => point.Z);
        if (!(right - left > 2 * sideInset) || !Near((left + right) / 2, last.X) ||
            !Near(capCorners.Max(point => point.Z), last.Z) ||
            capCorners.Any(point => !Near(point.Y, last.Y) || (!Near(point.X, left) && !Near(point.X, right)) ||
                (!Near(point.Z, capLow) && !Near(point.Z, last.Z))) ||
            planes.Count(surface => surface.LayerNumber == 2 && surface.ResolveModelPick() is { } pick &&
                (Near(pick.Normal.Dot(frame.AxisX), -1) && Near(basis.ToLocal(pick.Point).X, left) ||
                 Near(pick.Normal.Dot(frame.AxisX), 1) && Near(basis.ToLocal(pick.Point).X, right))) != 2)
            return null;

        double radius = double.Hypot(arcEnd.X - center.X, arcEnd.Y - center.Y);
        bool outer = Near(radius, curved.OuterBoundary.Radius - layerInset);
        if (outer == Near(radius, curved.InnerBoundary.Radius + layerInset))
            return null;
        var boundary = outer ? curved.OuterBoundary : curved.InnerBoundary;
        radius = boundary.Radius + (outer ? -layerInset : layerInset);
        var tangentNormal = new ModelVector3D(jointPlane.Normal.Dot(frame.AxisX), jointPlane.Normal.Dot(frame.AxisY), 0);
        if (!Near(jointPlane.Normal.Dot(frame.AxisZ), 0) ||
            ReadWallJoint(center, radius, basis.ToLocal(jointPlane.Origin), tangentNormal) is not { } joint ||
            !(joint.X < center.X && joint.Y < center.Y && joint.Y > arcEnd.Y) ||
            FindJoinedCut(straight, basis, bounds, left, right, last.Y, capLow, inset, diameter, profileCatalog) is not { } cut)
            return null;

        double angleFrom = AngleAt(joint), angleTo = AngleAt(arcEnd);
        if (!(angleFrom >= boundary.StartAngleRadians - Tolerance && angleTo <= boundary.EndAngleRadians + Tolerance &&
              angleTo - angleFrom > Tolerance))
            return null;
        var curve = curves.Where(surface => surface.ResolveModelPick() is { } pick &&
            (Subtract(pick.Point, curved.BottomCenter).Dot(pick.Normal with { Z = 0 }) > 0) == outer).ToArray();
        if (curve is not [var side])
            return null;
        var facets = side.ResolveContours(profileCatalog);
        var crossed = facets.Where(facet => facet.OuterBoundary.Min(point => AngleAt(basis.ToLocal(point))) < angleTo &&
            facet.OuterBoundary.Max(point => AngleAt(basis.ToLocal(point))) > angleFrom).ToArray();
        if (crossed.Length == 0 || !MatchesStaggeredSide(crossed, modifiers, basis, bounds, inset))
            return null;

        double wallPosition = outer ? left + sideInset : right - sideInset;
        var local = new ModelVector3D[count][];
        var paths = new ModelReinforcementPath[count];
        for (int i = 0; i < count; i++)
        {
            double z = i == count - 1 ? max.Z : min.Z + i * 2 * pitch;
            if (ReadJoinedAxisEnd(joint, wallPosition, z, cut, cover, diameter) is not { } end ||
                !(end.Y > joint.Y) || end.X <= left || end.X >= right)
                return null;

            local[i] = [end, joint with { Z = z }, arcEnd with { Z = z }];
            paths[i] = new(local[i].Select(frame.ToModelPoint).ToArray(),
                [new(1, frame.ToModelPoint(center with { Z = z }), frame.AxisZ, radius, angleTo - angleFrom)]);
        }

        return FitsBounds(local.SelectMany(points => points).ToArray(), bounds)
            ? new(grade, size, diameter, Array.AsReadOnly(paths)) : null;

        double AngleAt(ModelVector3D point)
        {
            var modelRadial = Subtract(frame.ToModelPoint(point), curved.BottomCenter);
            return Math.Atan2(curved.ReferenceRadial.Cross(modelRadial).Z, curved.ReferenceRadial.Dot(modelRadial));
        }
    }

    private static ModelVector3D? ReadWallJoint(ModelVector3D center, double radius, ModelVector3D planePoint,
        ModelVector3D normal)
    {
        double distance = Subtract(planePoint, center).Dot(normal);
        double square = radius * radius - distance * distance;
        if (!(square > 0) || !double.IsFinite(square))
            return null;
        var onPlane = Along(center, normal, distance);
        var direction = Tangent(normal);
        double reach = Math.Sqrt(square);
        var a = Along(onPlane, direction, reach);
        var b = Along(onPlane, direction, -reach);
        bool first = a.X < center.X && a.Y < center.Y;
        bool second = b.X < center.X && b.Y < center.Y;
        return first == second ? null : first ? a : b;
    }

    private static ModelCutBoundaryPlane? FindJoinedCut(ModelPart straight, WallFrame basis,
        ReinforcementGroupBounds bounds, double left, double right, double terminal, double capLow,
        double inset, double diameter, ProfileCatalogDocument? profileCatalog)
    {
        bool endsAtCap = bounds.Min.Z - inset >= capLow - Tolerance;
        ModelCutBoundaryPlane? slope = null;
        foreach (var operation in straight.GeometryOperations)
        {
            if (operation.ResolveContourCutGeometry(profileCatalog) is not { } plate)
                return null;
            var bottom = plate.NegativeFace.Select(basis.ToLocal).ToArray();
            var top = plate.PositiveFace.Select(basis.ToLocal).ToArray();
            var points = bottom.Concat(top).ToArray();
            if (points.Min(point => point.Z) > bounds.Max.Z + inset ||
                points.Max(point => point.Z) < bounds.Min.Z - inset)
                continue;

            if (endsAtCap || slope is not null || bounds.Max.Z >= capLow ||
                !Near(Math.Abs(plate.Normal.Dot(basis.Frame.AxisX)), 1) || plate.Arcs.Count != 0 ||
                points.Min(point => point.X) > left || points.Max(point => point.X) < right)
                return null;

            for (int i = 0; i < bottom.Length; i++)
            {
                var a = bottom[i];
                var b = bottom[(i + 1) % bottom.Length];
                double rise = b.Z - a.Z, run = b.Y - a.Y;
                if (!(rise * run > 0) || Math.Min(a.Z, b.Z) > bounds.Min.Z - diameter + Tolerance ||
                    Math.Max(a.Z, b.Z) < bounds.Max.Z - Tolerance)
                    continue;
                var normal = new ModelVector3D(0, Math.Abs(rise), -Math.Abs(run)).Unit()!.Value;
                if (bottom.Any(point => Subtract(point, a).Dot(normal) < -Tolerance))
                    continue;
                if (slope is not null)
                    return null;
                slope = new(a, normal);
            }

            if (slope is null)
                return null;
        }

        return endsAtCap ? new(new(0, terminal, 0), new(0, 1, 0)) : slope;
    }

    internal static ModelVector3D? ReadJoinedAxisEnd(ModelVector3D joint, double wallPosition, double station,
        ModelCutBoundaryPlane limit, double cover, double diameter)
    {
        var n = limit.Normal;
        if (!(n.Y > Tolerance))
            return null;
        double y = limit.Origin.Y - ((station - limit.Origin.Z) * n.Z) / n.Y;
        // The split leg retains the direction at its level before the one-diameter lap shift.
        double anchorY = y + diameter * n.Z / n.Y;
        if (!(anchorY > joint.Y) ||
            new ModelVector3D(wallPosition - joint.X, anchorY - joint.Y, 0).Unit() is not { } axis)
            return null;
        double alignment = axis.Dot(n);
        double clearance = cover + diameter / 2 * Math.Sqrt(Math.Max(0, 1 - alignment * alignment));
        y -= clearance / n.Y;
        return new(joint.X + (y - joint.Y) * axis.X / axis.Y, y, station);
    }
}
