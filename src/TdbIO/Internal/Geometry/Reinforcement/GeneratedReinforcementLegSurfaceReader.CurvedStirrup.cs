namespace TdbIO.Internal;

internal static partial class GeneratedReinforcementLegSurfaceReader
{
    internal static ModelGeneratedReinforcementPaths? ReadCurvedStirrups(ModelGeneratedReinforcementGroup group,
        ReinforcementCatalog? catalog, ProfileCatalogDocument? profileCatalog)
    {
        if (catalog is null || !ValidGroup(group, out var bounds) || group.Source is not
            {
                Splices.Count: 0, StoredPlaneOperationCount: 0, LegSurfaceIds.Count: 2, LegSurfaces: [var sideA, var sideB],
                ModifierIds.Count: var modifierCount, RebarModifiers: var modifiers,
                StoredSubtype9Definition:
                {
                    StoredFrame: { } frame, Attributes: { Text12: { } grade, Text16: { } size, Field24: > 0 and var bend },
                    Elements8: var faces,
                    Elements12: [{ Points: [var first, { Code: 40, Parameters: var arcParameters } middle, var join,
                            var continuation, ..], StoredSettings:
                        {
                            Field20: 1, Field24: 1, RequestedBarCount: null,
                            Values: [0, > 0 and var inset, > 0 and var pitch]
                        } }]
                }
            } ||
            modifiers.Count != modifierCount || !catalog.TryGetActualDiameter(grade, size, out double diameter) ||
            !(inset >= diameter / 2) || !double.IsFinite(inset) || !double.IsFinite(pitch) ||
            !Near(frame.AxisX.Dot(frame.AxisY), 0) || arcParameters != default ||
            !ReinforcementContourSectionReader.IsStraightVertex(first) ||
            !ReinforcementContourSectionReader.IsStraightVertex(join) ||
            !ReinforcementContourSectionReader.IsStraightVertex(continuation) ||
            !Near(first.Position.Y, middle.Position.Y) || !Near(first.Position.Y, join.Position.Y) ||
            !Near(first.Position.Y, continuation.Position.Y) ||
            Subtract(continuation.Position, join.Position).Unit() is not { } joinNormal ||
            GeneratedReinforcementFacetedGuideReader.ReadGuide(first.Position, middle.Position, join.Position) is not { } guide)
            return null;

        int count = group.Members.Count;
        double lastStation = (count - 1) * pitch;
        double limit = guide.Length - inset;
        if (!(lastStation <= limit + Tolerance && limit - lastStation < pitch - Tolerance) ||
            sideA is not { LayerNumber: 1, ParentPart.PolybeamPath: not null } ||
            sideB.LayerNumber != 1 || sideA.ParentPart != sideB.ParentPart)
            return null;

        var basis = new WallFrame(frame, AlongX: true);
        double low = bounds.Min.Y - inset, high = bounds.Max.Y + inset;
        if (!Near(low, first.Position.Y) || !(high > low) ||
            ReadStirrupFacets(sideA.ResolveContours(profileCatalog), basis, low, high) is not { } a ||
            ReadStirrupFacets(sideB.ResolveContours(profileCatalog), basis, low, high) is not { } b)
            return null;

        var sides = a.Concat(b).ToArray();
        var joins = sides.SelectMany(side => new[] { side.A, side.B })
            .Distinct().Where(point => IsJoinPoint(point)).Take(2).ToArray();
        if (joins is not [var nearJoin] ||
            !HasStirrupCaps(faces, sides, bounds, join.Position, joinNormal, low, high) ||
            FindCurvedStirrupHook(modifiers, basis, first.Position, nearJoin, join.Position, joinNormal) is not
                { AngleDegrees: 135, InnerRadius: > 0 and var hookRadius, StraightLength: > 0 and var hookLength, Field48: null })
            return null;

        return BuildCurvedStirrupPaths((guide, count, pitch, inset), a, b, bounds, frame,
            (diameter, bend + diameter / 2, hookRadius + diameter / 2, hookLength)) is { } paths
            ? new(grade, size, diameter, paths)
            : null;

        bool IsJoinPoint(ModelVector3D point) => Near(Subtract(point, join.Position).Dot(joinNormal), 0) &&
            double.Hypot(point.X - join.Position.X, point.Z - join.Position.Z) <= inset + Tolerance;
    }

    internal static IReadOnlyList<ModelReinforcementPath>? BuildCurvedStirrupPaths(
        (GeneratedReinforcementFacetedGuideReader.ArcGuide Arc, int Count, double Pitch, double Inset) layout,
        StirrupFacet[] firstSide, StirrupFacet[] secondSide, ReinforcementGroupBounds bounds, ModelReinforcementFrame frame,
        (double Diameter, double BendRadius, double HookRadius, double HookLength) section)
    {
        var (guide, count, pitch, inset) = layout;
        var paths = new List<ModelReinforcementPath>(count);
        var body = new List<ModelVector3D>();
        for (int i = 0; i < count; i++)
        {
            var (sin, cos) = Math.SinCos(i * pitch / guide.Radius);
            var radial = Add(Scale(guide.Start, cos), Scale(guide.Tangent, sin));
            var advance = Add(Scale(guide.Start, -sin), Scale(guide.Tangent, cos));
            if (FindStirrupRadius(firstSide, guide.Center, radial, inset) is not double left ||
                FindStirrupRadius(secondSide, guide.Center, radial, inset) is not double right ||
                Near(left, right))
                return null;

            var inside = Along(guide.Center, radial, Math.Min(left, right));
            var outside = Along(guide.Center, radial, Math.Max(left, right));
            var p0 = inside with { Y = bounds.Min.Y };
            var p1 = inside with { Y = bounds.Max.Y };
            var p2 = outside with { Y = bounds.Max.Y };
            var p3 = outside with { Y = bounds.Min.Y };
            body.AddRange([p0, p1, p2, p3]);

            // shortcut: The join uses the radial closing corner until the transition correction is decoded.
            var p4 = Along(p0, advance, -(section.Diameter + 1));
            var corners = new[] { p0, p1, p2, p3, p4 }.Select(frame.ToModelPoint).ToArray();
            var axis = (frame with { Origin = default }).ToModelPoint(advance);
            if (ReinforcementBendPath.CreateHookedStirrup(corners, axis, section.BendRadius,
                section.HookRadius, section.HookLength, hasStartHook: true) is not { } path)
                return null;

            paths.Add(path);
        }

        if (paths.Count == 0 || !FitsBounds(body.ToArray(), bounds) ||
            !Near(body.Min(point => point.Z), bounds.Min.Z) || !Near(body.Max(point => point.Z), bounds.Max.Z))
            return null;
        return paths.AsReadOnly();
    }

    private static StirrupFacet[]? ReadStirrupFacets(IReadOnlyList<ModelRebarLegSurfaceContour> contours,
        WallFrame basis, double low, double high)
    {
        if (contours.Count < 2)
            return null;

        var result = new StirrupFacet[contours.Count];
        for (int i = 0; i < contours.Count; i++)
        {
            var contour = contours[i];
            if (contour is not { Holes.Count: 0, OuterBoundary.Count: 4 })
                return null;

            var vertices = contour.OuterBoundary.Select(basis.ToLocal).ToArray();
            var bottom = vertices.Where(point => Near(point.Y, low)).ToArray();
            var top = vertices.Where(point => Near(point.Y, high)).ToArray();
            double y = contour.Normal.Dot(basis.Frame.AxisY);
            var normal = new ModelVector3D(contour.Normal.Dot(basis.Frame.AxisX), 0,
                contour.Normal.Dot(basis.Frame.AxisZ));
            if (!Near(y, 0) || bottom is not [var a, var b] || top.Length != 2 ||
                bottom.Any(point => !top.Any(other => Near(point.X, other.X) && Near(point.Z, other.Z))) ||
                normal.Unit() is not { } unit)
                return null;
            result[i] = new(a, b, unit);
        }
        return result;
    }

    private static bool HasStirrupCaps(IReadOnlyList<ReinforcementSubtype9Element> faces, StirrupFacet[] sides,
        ReinforcementGroupBounds bounds, ModelVector3D join, ModelVector3D normal, double low, double high)
    {
        var vertices = sides.SelectMany(side => new[] { side.A, side.B }).ToArray();
        int caps = 0;
        double last = Math.Max((bounds.Min.X - join.X) * normal.X, (bounds.Max.X - join.X) * normal.X) +
            Math.Max((bounds.Min.Z - join.Z) * normal.Z, (bounds.Max.Z - join.Z) * normal.Z);
        foreach (var face in faces)
        {
            if (face.Points is not { Count: >= 3 } points)
                return false;

            double y = points[0].Position.Y;
            if ((Near(y, low) || Near(y, high)) && points.All(point => Near(point.Position.Y, y)) &&
                vertices.All(vertex => points.Any(point => Near(vertex.X, point.Position.X) && Near(vertex.Z, point.Position.Z))) &&
                points.All(point => ReinforcementContourSectionReader.IsStraightVertex(point) &&
                    vertices.Any(vertex => Near(vertex.X, point.Position.X) && Near(vertex.Z, point.Position.Z))))
                caps |= Near(y, low) ? 1 : 2;
            else if (points.Any(point => !(Subtract(point.Position, join).Dot(normal) > last + Tolerance)))
                return false;
        }

        return caps == 3;
    }

    private static RebarEndDetailHookSettings? FindCurvedStirrupHook(IReadOnlyList<ModelRebarModifier> modifiers,
        WallFrame basis, ModelVector3D start, ModelVector3D nearJoin, ModelVector3D join, ModelVector3D normal)
    {
        RebarEndDetailHookSettings? result = null;
        foreach (var modifier in modifiers)
        {
            if (modifier.ModelLine is not [var a, var b])
                return null;
            var first = basis.ToLocal(a);
            var last = basis.ToLocal(b);
            if ((Close(first, start) && Close(last, nearJoin)) || (Close(last, start) && Close(first, nearJoin)))
            {
                if (result is not null || !modifier.HasSupportedHookLayout || modifier.StoredEndDetailHookSettings is not { } settings)
                    return null;
                result = settings;
            }
            else if (!(Subtract(first, join).Dot(normal) >= -Tolerance && Subtract(last, join).Dot(normal) >= -Tolerance))
                return null;
        }
        return result;
    }

    internal static double? FindStirrupRadius(StirrupFacet[] facets,
        ModelVector3D center, ModelVector3D radial, double inset)
    {
        double? result = null;
        foreach (var facet in facets)
        {
            double alignment = radial.Dot(facet.Normal);
            if (Math.Abs(alignment) <= Tolerance)
                continue;
            double radius = Subtract(facet.A, center).Dot(facet.Normal) / alignment;
            var edge = Subtract(facet.B, facet.A);
            double fraction = Subtract(Along(center, radial, radius), facet.A).Dot(edge) / edge.Dot(edge);
            if (!(radius > 0 && fraction >= -Tolerance && fraction <= 1 + Tolerance))
                continue;
            if (result is not null)
                return null;
            result = radius - inset / alignment;
        }
        return result;
    }

    internal readonly record struct StirrupFacet(ModelVector3D A, ModelVector3D B, ModelVector3D Normal);
}
