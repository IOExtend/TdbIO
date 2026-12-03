namespace TdbIO.Internal;

internal static partial class GeneratedReinforcementLegSurfaceReader
{
    internal static ModelGeneratedReinforcementPaths? ReadSplitEndLoops(ModelGeneratedReinforcementGroup group,
        ReinforcementCatalog? catalog, ProfileCatalogDocument? profileCatalog)
    {
        if (catalog is null || !ValidGroup(group, out var bounds) || !IsCurved(bounds) ||
            group.Source is not
            {
                Splices.Count: 0, StoredPlaneOperationCount: 0, LegSurfaces: var surfaces,
                LegSurfaceIds.Count: var surfaceCount, RebarModifiers: var modifiers, ModifierIds.Count: var modifierCount,
                StoredSubtype9Definition:
                {
                    StoredFrame: { } frame, Attributes: { Text12: { } grade, Text16: { } size, Field24: > 0 and var bend },
                    Elements8.Count: 0,
                    Elements12: [{ Points: [var g0, var g1], StoredSettings:
                        {
                            Field20: 1, Field24: 1, RequestedBarCount: null,
                            Values: [> 0 and var inset, > 0 and var sideInset, > 0 and var pitch]
                        } }]
                }
            } source ||
            surfaces.Count != surfaceCount || modifiers.Count != modifierCount ||
            !catalog.TryGetActualDiameter(grade, size, out double diameter) || !Near(sideInset - inset, diameter) ||
            !Near(frame.AxisX.Dot(frame.AxisY), 0) || !Close(frame.AxisZ, new(0, 0, 1)))
            return null;

        var (min, max) = bounds;
        var first = g0.Position;
        var last = g1.Position;
        int count = group.Members.Count;
        double cover = inset - diameter / 2;
        double station = (min.Z - first.Z - inset) / pitch;
        if (!(cover > 0) || !Finite(first) || !Finite(last) || !(station >= -Tolerance) ||
            !Near(min.Z, first.Z + inset + Math.Round(station) * pitch) ||
            !Near(max.Z - min.Z, (count - 1) * pitch + diameter) || !Near(max.Y, last.Y - inset))
            return null;

        var basis = new WallFrame(frame, AlongX: false);
        if (ReadTerminalLap(modifiers, basis, bounds, min.X - sideInset, max.X + sideInset, last.Y, staggered: false)
                is not { } lap ||
            !Near(min.Y, last.Y - cover - lap))
            return null;

        var stepped = source.GeneratedGroups.Where(other => other.StoredBounds is { } extent &&
                Near(extent.Min.X, extent.Max.X) && (Near(extent.Min.X, min.X) || Near(extent.Min.X, max.X)) &&
                Near(extent.Max.Z + diameter, max.Z) && extent.Min.Z > min.Z)
            .Where(other => ReadSplitWall(other, catalog, profileCatalog, staggered: false) is not null)
            .OrderBy(other => other.StoredBounds!.Value.Min.X).Take(3).ToArray();
        if (stepped is not [var left, var right] ||
            !Near(left.StoredBounds!.Value.Min.X, min.X) || !Near(right.StoredBounds!.Value.Min.X, max.X) ||
            !Near(left.StoredBounds.Value.Min.Z, right.StoredBounds.Value.Min.Z) ||
            left.Members.Count != right.Members.Count)
            return null;
        int shifted = count - left.Members.Count;
        if (shifted <= 0 || !Near(left.StoredBounds.Value.Min.Z, min.Z + shifted * pitch))
            return null;

        var lapped = source.GeneratedGroups.Where(other => other.Members.Count >= 2 && other.StoredBounds is { } extent &&
                IsCurved(extent) && extent.Max.Y < min.Y)
            .Select(other => ReadJoinedSplitWall(other, catalog, profileCatalog, nearLap: true))
            .OfType<ModelGeneratedReinforcementPaths>().Select(result => result.Paths[^1])
            .Select(path => (End: basis.ToLocal(path.Vertices[0]), Joint: basis.ToLocal(path.Vertices[1])))
            .Where(path => Near(path.End.X, min.X) || Near(path.End.X, max.X))
            .OrderBy(path => path.End.X).Take(3).ToArray();
        if (lapped is not [var low, var high] ||
            !Near(low.End.X, min.X) || !Near(high.End.X, max.X))
            return null;

        var curves = surfaces.Where(surface => surface is { LayerNumber: 3, ParentPart.PolybeamPath: not null }).ToArray();
        if (curves is not [var a, var b] || a.ParentPart != b.ParentPart)
            return null;
        var facets = curves.SelectMany(surface => surface.ResolveContours(profileCatalog)).ToArray();
        if (facets.Length == 0)
            return null;
        double top = facets[0].OuterBoundary.Max(point => basis.ToLocal(point).Z);
        if (!(top > min.Z && top < max.Z) ||
            facets.Any(facet => !Near(facet.OuterBoundary.Max(point => basis.ToLocal(point).Z), top) ||
                !SpansVerticalBand(facet, basis, min.Z, top)))
            return null;

        var end = new ModelCutBoundaryPlane(new(0, last.Y, 0), new(0, 1, 0));
        if (ProjectedEnd(low.Joint, min.X) is not { } leftEnd || ProjectedEnd(high.Joint, max.X) is not { } rightEnd)
            return null;

        var paths = new ModelReinforcementPath[count];
        for (int i = 0; i < count; i++)
        {
            double z = i == count - 1 ? max.Z : min.Z + i * pitch + (i >= shifted ? diameter : 0);
            if (Near(z, top) || ReadSplitEndLoopPath(frame, min.X, max.X, max.Y, z,
                z < top ? leftEnd : min.Y, z < top ? rightEnd : min.Y, bend + diameter / 2) is not { } path)
                return null;
            paths[i] = path;
        }

        return new(grade, size, diameter, Array.AsReadOnly(paths));

        double? ProjectedEnd(ModelVector3D joint, double x) =>
            ReadJoinedAxisDirection(joint, x, min.Z, end, 0, out _) is { } axis
                ? last.Y - cover - lap * axis.Y : null;
    }

    internal static ModelReinforcementPath? ReadSplitEndLoopPath(ModelReinforcementFrame frame,
        double left, double right, double web, double z, double leftEnd, double rightEnd, double radius) =>
        ReinforcementBendPath.CreatePlainPolyline(
            [frame.ToModelPoint(new(right, rightEnd, z)), frame.ToModelPoint(new(right, web, z)),
             frame.ToModelPoint(new(left, web, z)), frame.ToModelPoint(new(left, leftEnd, z))], radius);
}
