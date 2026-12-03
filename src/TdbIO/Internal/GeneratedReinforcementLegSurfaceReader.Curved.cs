namespace TdbIO.Internal;

internal static partial class GeneratedReinforcementLegSurfaceReader
{
    private const double AnchorTolerance = 1e-5;

    private static ModelStraightReinforcementAxis[]? ReadCurved(ModelGeneratedReinforcementGroup group,
        ModelReinforcement source, ModelReinforcementFrame frame, Guide guide, ProfileCatalogDocument? profileCatalog)
    {
        if (guide.Points is not [var start, var joint, var end] ||
            guide.Points.Any(point => !ReinforcementContourSectionReader.IsStraightVertex(point) ||
                !Near(point.Position.Z, joint.Position.Z)) ||
            !Near(frame.AxisZ.Z, 1) || !Near(frame.AxisZ.X, 0) || !Near(frame.AxisZ.Y, 0))
            return null;

        var surfaces = source.LegSurfaces.Where(surface => surface.ParentPart?.PolybeamPath is not null).ToArray();
        if (surfaces is not [var a, var b] || a.ParentPart is not { } parent || b.ParentPart != parent ||
            parent.ResolveRectangularPolybeamGeometry(applyFittings: false) is not { } stock)
            return null;
        var firstStrip = a.ResolveContours(profileCatalog);
        var secondStrip = b.ResolveContours(profileCatalog);
        int facets = firstStrip.Count;
        if (facets < 2 || facets != secondStrip.Count)
            return null;

        double step = stock.OuterBoundary.SweepRadians / facets;
        var firstNormal = RadialAt(stock.ReferenceRadial, step / 2);
        bool firstIsOuter = firstStrip[0].Normal.Dot(firstNormal) > 0;
        var outerStrip = firstIsOuter ? firstStrip : secondStrip;
        var innerStrip = firstIsOuter ? secondStrip : firstStrip;
        double bottom = outerStrip[0].OuterBoundary.Min(point => point.Z);
        double top = outerStrip[0].OuterBoundary.Max(point => point.Z);
        double outer = stock.OuterBoundary.Radius, inner = stock.InnerBoundary.Radius;
        if (!(top - bottom > Tolerance) || !IsFullStrip(outerStrip, outer, 1) || !IsFullStrip(innerStrip, inner, -1) ||
            !MatchesJoint(CurvePoint(0, outer, top), frame.ToModelPoint(joint.Position),
                frame.ToModelPoint(start.Position), guide.Inset) ||
            !Close(frame.ToModelPoint(end.Position), CurvePoint(facets, outer, top)))
            return null;

        var curvedGroups = source.GeneratedGroups
            .Where(item => item.StoredBounds is { } bounds && IsCurved(bounds)).ToArray();
        if (curvedGroups is not [var firstGroup, var secondGroup] ||
            (group != firstGroup && group != secondGroup) ||
            !ValidGroup(firstGroup, out var firstBounds) || !ValidGroup(secondGroup, out var secondBounds) ||
            !Near(firstBounds.Min.Z, secondBounds.Min.Z) || !Near(firstBounds.Max.Z, secondBounds.Max.Z))
            return null;
        var basis = new WallFrame(frame, true);
        double lower = firstBounds.Min.Z, upper = firstBounds.Max.Z;
        if (lower < basis.ToLocal(new(0, 0, bottom)).Z - Tolerance ||
            upper > basis.ToLocal(new(0, 0, top)).Z + Tolerance ||
            ReadFlatGap(source, frame, start.Position, joint.Position, guide, stock.ReferenceRadial, profileCatalog) is not { } flatGap)
            return null;

        var normals = Enumerable.Range(0, facets).Select(i => RadialAt(stock.ReferenceRadial, (i + 0.5) * step)).ToArray();
        double chord = 2 * outer * Math.Sin(step / 2);
        double tail = chord * facets - guide.EndInset;
        double outerApothem = outer * Math.Cos(step / 2);
        double innerApothem = inner * Math.Cos(step / 2);
        double innerHalf = inner * Math.Sin(step / 2);
        if (FindAnchor(basis, curvedGroups, stock.BottomCenter, normals, chord, outerApothem - guide.Inset,
            guide.Pitch - flatGap) is not { } anchor)
            return null;

        int count = Math.Max(firstGroup.Members.Count, secondGroup.Members.Count);
        if (!MatchesPitch(tail - anchor, count, guide.Pitch))
            return null;
        var outerAxes = new ModelVector3D[count];
        var innerAxes = new List<ModelVector3D>(count);
        for (int i = 0; i < count; i++)
        {
            double station = i == count - 1 ? tail : anchor + i * guide.Pitch;
            int chordIndex = Math.Min((int)(station / chord), facets - 1);
            var normal = normals[chordIndex];
            var point = Along(Scale(normal, outerApothem), Tangent(normal), station - (chordIndex + 0.5) * chord);
            outerAxes[i] = basis.ToLocal(Along(Add(stock.BottomCenter, point), normal, -guide.Inset));
            if (!ProjectInner(point, normal, normals, innerApothem, innerHalf, guide.Inset, out var projected))
                return null;
            if (projected is { } innerPoint)
                innerAxes.Add(basis.ToLocal(Add(stock.BottomCenter, innerPoint)));
            else if (i != count - 1)
                return null;
        }

        var innerPoints = innerAxes.ToArray();
        int? firstOuter = firstGroup.Members.Count == outerAxes.Length && secondGroup.Members.Count == innerPoints.Length
            ? ReadExchange(outerAxes, innerPoints, firstBounds, secondBounds) : null;
        int? secondOuter = secondGroup.Members.Count == outerAxes.Length && firstGroup.Members.Count == innerPoints.Length
            ? ReadExchange(outerAxes, innerPoints, secondBounds, firstBounds) : null;
        if ((firstOuter is null) == (secondOuter is null))
            return null;

        bool wantOuter = group == (firstOuter.HasValue ? firstGroup : secondGroup);
        var points = wantOuter ? outerAxes : innerPoints;
        var other = wantOuter ? innerPoints : outerAxes;
        int exchange = firstOuter ?? secondOuter!.Value;
        var bounds = group == firstGroup ? firstBounds : secondBounds;
        var axes = new ModelStraightReinforcementAxis[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            var p = i == exchange ? other[i] : points[i];
            var low = frame.ToModelPoint(p with { Z = bounds.Min.Z });
            var high = frame.ToModelPoint(p with { Z = bounds.Max.Z });
            if (!Finite(low) || !Finite(high))
                return null;
            axes[i] = new(low, high);
        }
        return axes;

        ModelVector3D CurvePoint(int index, double radius, double z) =>
            Along(stock.BottomCenter, RadialAt(stock.ReferenceRadial, step * index), radius) with { Z = z };

        bool IsFullStrip(IReadOnlyList<ModelRebarLegSurfaceContour> strip, double radius, int side)
        {
            for (int i = 0; i < strip.Count; i++)
            {
                var contour = strip[i];
                var ring = contour.OuterBoundary;
                var normal = RadialAt(stock.ReferenceRadial, (i + 0.5) * step);
                if (contour.Holes.Count != 0 || ring.Count != 4 || !Near(contour.Normal.Dot(normal), side) ||
                    !ring.Any(point => Close(point, CurvePoint(i, radius, bottom))) ||
                    !ring.Any(point => Close(point, CurvePoint(i, radius, top))) ||
                    !ring.Any(point => Close(point, CurvePoint(i + 1, radius, bottom))) ||
                    !ring.Any(point => Close(point, CurvePoint(i + 1, radius, top))))
                    return false;
            }
            return true;
        }
    }

    private static double? ReadFlatGap(ModelReinforcement source, ModelReinforcementFrame frame, ModelVector3D start,
        ModelVector3D joint, Guide guide, ModelVector3D radial, ProfileCatalogDocument? profileCatalog)
    {
        var basis = new WallFrame(frame, !Near(start.X, joint.X));
        double run = basis.Station(start) - basis.Station(joint);
        double side = basis.DepthAxis.Dot(radial);
        if (Near(run, 0) || !Near(basis.Depth(start), basis.Depth(joint)) || Near(side, 0))
            return null;
        double depth = basis.Depth(joint) - Math.Sign(side) * guide.Inset;
        if (FindWall(source.LegSurfaces, basis, depth, guide.Inset, profileCatalog) is null)
            return null;

        double first = double.PositiveInfinity;
        foreach (var group in source.GeneratedGroups)
        {
            if (!ValidGroup(group, out var bounds) || IsCurved(bounds) ||
                !Near(basis.Depth(bounds.Min), depth) || !Near(basis.Depth(bounds.Max), depth))
                continue;
            double a = (basis.Station(bounds.Min) - basis.Station(joint)) * Math.Sign(run);
            double b = (basis.Station(bounds.Max) - basis.Station(joint)) * Math.Sign(run);
            double near = Math.Min(a, b), far = Math.Max(a, b);
            if (near >= 0 && far <= Math.Abs(run) + Tolerance && MatchesPitch(far - near, group.Members.Count, guide.Pitch))
                first = Math.Min(first, near);
        }
        return first < guide.Pitch ? first : null;
    }

    private static double? FindAnchor(WallFrame basis, IReadOnlyList<ModelGeneratedReinforcementGroup> groups,
        ModelVector3D center, IReadOnlyList<ModelVector3D> normals, double chord, double axisApothem, double estimated)
    {
        int chordIndex = (int)(estimated / chord);
        if (chordIndex < 0 || chordIndex >= normals.Count)
            return null;
        var normal = normals[chordIndex];
        double? anchor = null;
        foreach (var group in groups)
        {
            var bounds = group.StoredBounds!.Value;
            foreach (double x in new[] { bounds.Min.X, bounds.Max.X })
            foreach (double y in new[] { bounds.Min.Y, bounds.Max.Y })
            {
                var delta = Subtract(basis.Frame.ToModelPoint(new(x, y, bounds.Min.Z)), center);
                double candidate = (chordIndex + 0.5) * chord + delta.Dot(Tangent(normal));
                if (candidate < chordIndex * chord || candidate > (chordIndex + 1) * chord ||
                    !Near(delta.Dot(normal), axisApothem) || Math.Abs(candidate - estimated) > AnchorTolerance)
                    continue;
                if (anchor is double prior && !Near(candidate, prior))
                    return null;
                anchor = candidate;
            }
        }
        return anchor;
    }

    private static bool ProjectInner(ModelVector3D point, ModelVector3D guideNormal,
        IReadOnlyList<ModelVector3D> normals, double apothem, double half, double inset, out ModelVector3D? projected)
    {
        projected = null;
        double nearest = double.PositiveInfinity;
        bool ambiguous = false;
        foreach (var normal in normals)
        {
            double alignment = guideNormal.Dot(normal);
            if (alignment <= Tolerance) continue;
            double distance = (point.Dot(normal) - apothem) / alignment;
            if (!(distance > inset) ||
                Math.Abs(Along(point, guideNormal, -distance).Dot(Tangent(normal))) > half + Tolerance)
                continue;
            if (Near(distance, nearest))
                ambiguous = true;
            else if (distance < nearest)
            {
                // Choose the facet on the concrete boundary before shifting its plane by the inset.
                double axisDistance = distance - inset / alignment;
                if (!(axisDistance > inset)) return false;
                projected = Along(point, guideNormal, -axisDistance);
                nearest = distance;
                ambiguous = false;
            }
        }
        return !ambiguous;
    }

    private static int? ReadExchange(ModelVector3D[] outer, ModelVector3D[] inner,
        ReinforcementGroupBounds outerBounds, ReinforcementGroupBounds innerBounds)
    {
        if (FitsBounds(outer, outerBounds) && FitsBounds(inner, innerBounds))
            return -1;
        if (OutsideStation(outer, outerBounds) is not { } a || OutsideStation(inner, innerBounds) is not { } b ||
            (a >= 0 && b >= 0 && a != b))
            return null;
        // An outlying point must be exchanged at its own station; the replacement must match both saved bounds.
        int index = Math.Max(a, b);
        return index >= 0 && index < outer.Length && index < inner.Length &&
            FitsBounds(outer, outerBounds, index, inner[index]) && FitsBounds(inner, innerBounds, index, outer[index])
            ? index : null;
    }

    private static int? OutsideStation(ModelVector3D[] points, ReinforcementGroupBounds bounds)
    {
        int outside = -1;
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            if (p.X >= bounds.Min.X - Tolerance && p.X <= bounds.Max.X + Tolerance &&
                p.Y >= bounds.Min.Y - Tolerance && p.Y <= bounds.Max.Y + Tolerance)
                continue;
            if (outside >= 0) return null;
            outside = i;
        }
        return outside;
    }

    private static bool FitsBounds(ModelVector3D[] points, ReinforcementGroupBounds bounds,
        int exchange = -1, ModelVector3D replacement = default)
    {
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        for (int i = 0; i < points.Length; i++)
        {
            var p = i == exchange ? replacement : points[i];
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X);
            maxY = Math.Max(maxY, p.Y);
        }
        return Near(minX, bounds.Min.X) && Near(minY, bounds.Min.Y) &&
            Near(maxX, bounds.Max.X) && Near(maxY, bounds.Max.Y);
    }

    private static bool ValidGroup(ModelGeneratedReinforcementGroup group, out ReinforcementGroupBounds bounds)
    {
        bounds = group.StoredBounds.GetValueOrDefault();
        return group is { StoredBounds: not null, StoredPlaneOperationCount: 0, Members.Count: >= 2 } &&
            Finite(bounds.Min) && Finite(bounds.Max) && bounds.Max.Z - bounds.Min.Z > Tolerance;
    }

    private static bool MatchesJoint(ModelVector3D curveStart, ModelVector3D guideJoint,
        ModelVector3D flatEnd, double inset)
    {
        var offset = Subtract(curveStart, guideJoint);
        // The guide joint is on the fitted straight wall. Only the longitudinal station transfers to the arc.
        return Subtract(flatEnd, guideJoint).Unit() is { } straight &&
            Math.Abs(offset.Dot(straight)) <= AnchorTolerance &&
            Near(offset.Z, 0) && offset.Dot(offset) <= inset * inset;
    }

    private static ModelVector3D RadialAt(ModelVector3D radial, double angle)
    {
        var (sin, cos) = Math.SinCos(angle);
        return new(radial.X * cos - radial.Y * sin, radial.Y * cos + radial.X * sin, 0);
    }

    private static ModelVector3D Tangent(ModelVector3D normal) => new(-normal.Y, normal.X, 0);
    private static ModelVector3D Scale(ModelVector3D v, double factor) => new(v.X * factor, v.Y * factor, v.Z * factor);
    private static ModelVector3D Add(ModelVector3D a, ModelVector3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    private static ModelVector3D Subtract(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    private static ModelVector3D Along(ModelVector3D origin, ModelVector3D direction, double distance) =>
        Add(origin, Scale(direction, distance));
    private static bool Close(ModelVector3D a, ModelVector3D b) =>
        double.Hypot(double.Hypot(a.X - b.X, a.Y - b.Y), a.Z - b.Z) <= Tolerance;
}
