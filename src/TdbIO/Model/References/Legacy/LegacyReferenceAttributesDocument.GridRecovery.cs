namespace TdbIO;

public sealed partial class LegacyReferenceAttributesDocument
{
    /// <summary>Recovers labeled axes from a ZKit drawable and the oriented bounds of its foreign object.</summary>
    /// <param name="objects">The foreign objects table from the same reference cache.</param>
    /// <param name="drawables">The ZKit drawable links.</param>
    /// <param name="zkit">The placed ZKit geometry table.</param>
    /// <returns>Verified line-only drawables with their stored segments in saved axis order.</returns>
    /// <remarks>Uses the box directions and solves for a translation consistent with the stored float offsets.
    /// Every labeled axis must map to a distinct saved line. PlacedSegments is populated in cache metres.</remarks>
    public IEnumerable<LegacyReferenceGridPlacement> RecoverZKitGridPlacements(LegacyReferenceObjectsDocument objects,
        LegacyReferenceDrawablesDocument drawables, LegacyReferenceZKitDocument zkit)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(drawables);
        ArgumentNullException.ThrowIfNull(zkit);
        if (GridAxes.Count == 0 || objects.OrientedBounds.Count == 0) yield break;

        var axesByObject = GridAxesByObject();
        var meshes = ZKitLineMeshes(zkit);
        foreach (var link in drawables.Links)
        {
            if (!axesByObject.TryGetValue(link.ObjectId, out var axes) ||
                !objects.OrientedBounds.TryGetValue(link.ObjectId, out var bounds) ||
                !meshes.TryGetValue(link.Id, out var mesh) || mesh.LineVertexIndices.Count != 2L * axes.Count)
                continue;

            if (MatchOrientedGrid(axes, bounds, mesh) is { } segments)
                yield return new(link.AsPlacedInstance(), axes) { PlacedSegments = segments };
        }
    }

    private static IReadOnlyList<TrimBimLineSegment>? MatchOrientedGrid(
        IReadOnlyList<LegacyReferenceGridAxis> axes, LegacyReferenceOrientedBounds bounds, LegacyReferenceZKitMesh mesh)
    {
        var axisX = bounds.AxisX;
        var axisZ = bounds.AxisZ;
        // The instance has a right-handed frame. The box's own limit coordinates use the opposite Y.
        var axisY = axisZ.Cross(axisX);
        var projected = axes.Select(axis => new TrimBimLineSegment(Project(axis.Start), Project(axis.End))).ToArray();
        var stored = ReadZKitLineOffsets(mesh).ToArray();

        double? dx = RecoverOffset(projected, stored, point => point.X);
        double? dy = RecoverOffset(projected, stored, point => point.Y);
        double? dz = RecoverOffset(projected, stored, point => point.Z);
        if (dx is not double x || dy is not double y || dz is not double z) return null;

        var encoded = projected.Select(line => new TrimBimLineSegment(Encode(line.Start), Encode(line.End))).ToArray();
        if (!MatchesGridLines(stored, encoded)) return null;
        var placed = encoded.Select(line => new TrimBimLineSegment(InCache(line.Start), InCache(line.End))).ToArray();
        foreach (var line in placed)
            if (line.Start == line.End || !IsFinite(line.Start) || !IsFinite(line.End))
                return null;
        return Array.AsReadOnly(placed);

        static bool IsFinite(ModelVector3D point) =>
            double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z);

        ModelVector3D Project(ModelVector3D point)
        {
            double localX = point.X * MetresPerMillimetre;
            double localY = point.Y * MetresPerMillimetre;
            double localZ = point.Z * MetresPerMillimetre;
            return new(axisX.X * localX + axisY.X * localY + axisZ.X * localZ,
                axisX.Y * localX + axisY.Y * localY + axisZ.Y * localZ,
                axisX.Z * localX + axisY.Z * localY + axisZ.Z * localZ);
        }

        ModelVector3D Encode(ModelVector3D point) =>
            new((float)(point.X + x), (float)(point.Y + y), (float)(point.Z + z));

        ModelVector3D InCache(ModelVector3D offset) =>
            new(mesh.Origin.X + offset.X, mesh.Origin.Y + offset.Y, mesh.Origin.Z + offset.Z);
    }

    private static double? RecoverOffset(IReadOnlyList<TrimBimLineSegment> projected,
        IReadOnlyList<TrimBimLineSegment> stored, Func<ModelVector3D, double> coordinate)
    {
        var local = SortedEndpoints(projected, coordinate);
        var saved = SortedEndpoints(stored, coordinate);
        double lower = double.NegativeInfinity, upper = double.PositiveInfinity;
        // Translation followed by rounding preserves scalar order, including coincident endpoints.
        for (int index = 0; index < local.Length; index++)
        {
            double value = saved[index];
            double before = MathF.BitDecrement((float)value);
            double after = MathF.BitIncrement((float)value);
            if (double.IsNegativeInfinity(before)) before = value - (after - value);
            if (double.IsPositiveInfinity(after)) after = value + (value - before);
            lower = Math.Max(lower, (before + value) * 0.5 - local[index]);
            upper = Math.Min(upper, (after + value) * 0.5 - local[index]);
        }
        return lower <= upper && double.IsFinite(lower) && double.IsFinite(upper) ? lower * 0.5 + upper * 0.5 : null;
    }

    private static double[] SortedEndpoints(IReadOnlyList<TrimBimLineSegment> lines, Func<ModelVector3D, double> coordinate)
    {
        var endpoints = new double[2 * lines.Count];
        for (int index = 0; index < lines.Count; index++)
        {
            endpoints[2 * index] = coordinate(lines[index].Start);
            endpoints[2 * index + 1] = coordinate(lines[index].End);
        }
        Array.Sort(endpoints);
        return endpoints;
    }
}
