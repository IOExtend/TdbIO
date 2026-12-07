namespace TdbIO.Internal;

internal static partial class GeneratedReinforcementLegSurfaceReader
{
    internal static ModelGeneratedReinforcementGeometry? ReadCutStaggeredWall(ModelGeneratedReinforcementGroup group,
        ReinforcementCatalog? catalog, ProfileCatalogDocument? profileCatalog)
    {
        if (catalog is null || !ValidGroup(group, out var bounds) || !Near(bounds.Min.X, bounds.Max.X) ||
            group.Source is not
            {
                StoredSubtype9Definition:
                {
                    StoredFrame: { } frame, Attributes: { Text12: { } grade, Text16: { } size },
                    Elements12: [{ Points: [var g0, var g1], StoredSettings:
                        {
                            Field20: 1, Field24: 1, RequestedBarCount: null,
                            Values: [> 0 and var inset, > 0 and var sideInset, > 0 and var pitch]
                        } }]
                }
            } source ||
            !catalog.TryGetActualDiameter(grade, size, out double diameter) || !Near(sideInset - inset, diameter))
            return null;

        var (min, max) = bounds;
        var last = g1.Position;
        int count = group.Members.Count;
        double station = (min.Z - g0.Position.Z - sideInset) / pitch;
        double cover = inset - diameter / 2;
        if (!(cover > 0) || !Finite(last) || !(station >= -Tolerance) ||
            !Near(min.Z, g0.Position.Z + sideInset + Math.Round(station) * pitch) ||
            !Near(max.Z - min.Z, (count - 1) * 2 * pitch) || !(max.Y < last.Y - cover - Tolerance))
            return null;

        var basis = new WallFrame(frame, AlongX: false);
        var mates = source.GeneratedGroups.Where(other => other.Members.Count >= 2 && other.StoredBounds is { } extent &&
                IsCurved(extent) && extent.Max.Z > max.Z)
            .Select(other => ReadJoinedSplitWall(other, catalog, profileCatalog, nearLap: true))
            .Where(result => result is not null).Select(result => result!.Paths[^1])
            .Where(path => Near(basis.ToLocal(path.Vertices[0]).X, min.X)).Take(2).ToArray();
        if (mates is not [var mate])
            return null;

        var caps = source.LegSurfaces.Where(surface => surface.LayerNumber == 1 && surface.ParentPart is not null).ToArray();
        if (caps is not [{ ParentPart: { } parent } cap] ||
            cap.ResolvePlanarContour(profileCatalog) is not { OuterBoundary.Count: 4, Holes.Count: 0 } capFace)
            return null;
        var corners = capFace.OuterBoundary.Select(basis.ToLocal).ToArray();
        double low = corners.Min(point => point.Z);
        if (!(max.Z + inset < low) ||
            FindJoinedCut(parent, basis, bounds, corners.Min(point => point.X), corners.Max(point => point.X),
                last.Y, low, inset, diameter, profileCatalog) is not { } cut)
            return null;

        var lapLengths = source.RebarModifiers
            .Where(modifier => modifier.StoredSplitterSettings is { } settings && IsStaggeredSplitter(settings))
            .Select(modifier => modifier.StoredSplitterSettings!.Value.LapLength).ToArray();
        if (lapLengths is not [var lap, var otherLap] || !Near(lap, otherLap))
            return null;

        var joint = basis.ToLocal(mate.Vertices[1]);
        var lapEnd = basis.ToLocal(mate.Vertices[0]);
        var capPlane = new ModelCutBoundaryPlane(new(0, last.Y, 0), new(0, 1, 0));
        if (ReadJoinedAxisDirection(joint, min.X, lapEnd.Z, capPlane, 0, out _) is not { } capDirection)
            return null;
        double along = (lapEnd.Y - joint.Y) / capDirection.Y - lap;
        if (!(along > 0))
            return null;

        var axes = new ModelStraightReinforcementAxis[count];
        double firstStart = double.PositiveInfinity;
        double lastEnd = double.NegativeInfinity;
        var straight = joint with { X = min.X };
        for (int i = 0; i < count; i++)
        {
            double z = i == count - 1 ? max.Z : min.Z + i * 2 * pitch;
            if (ProjectJoinedLap(joint, min.X, z, cut, diameter, along) is not { } start ||
                ReadJoinedAxisEnd(straight, min.X, z, cut, cover, diameter, 0) is not { } end ||
                !(end.Y > start + Tolerance))
                return null;
            firstStart = Math.Min(firstStart, start);
            lastEnd = Math.Max(lastEnd, end.Y);
            axes[i] = new(frame.ToModelPoint(new(min.X, start, z)), frame.ToModelPoint(end));
        }

        return Near(firstStart, min.Y) && Near(lastEnd, max.Y) ?
            new(grade, size, diameter, null, Array.AsReadOnly(axes)) : null;
    }
}
