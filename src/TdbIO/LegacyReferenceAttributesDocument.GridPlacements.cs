namespace TdbIO;

public sealed partial class LegacyReferenceAttributesDocument
{
    private const double MetresPerMillimetre = 0.001;

    /// <summary>Matches saved grid axes to complete straight-line instances from the same reference cache.</summary>
    /// <param name="instances">The instances in saved order.</param>
    /// <param name="definitions">The available curve definitions with unique definition keys.</param>
    /// <returns>Distinct matching instances in first occurrence order, with axes in attribute order.</returns>
    /// <remarks>Both endpoints must match in either direction, after expressing the coordinates in metres
    /// and rounding them to nine decimal places. Axis coordinates in the result remain local millimetres.</remarks>
    public IEnumerable<LegacyReferenceGridPlacement> ResolveGridPlacements(IEnumerable<LegacyReferenceInstance> instances,
        IEnumerable<LegacyReferenceCurveSet> definitions)
    {
        ArgumentNullException.ThrowIfNull(instances);
        ArgumentNullException.ThrowIfNull(definitions);
        if (GridAxes.Count == 0) yield break;

        var curvesById = definitions.ToDictionary(curve => curve.Id);
        var axesByObject = GridAxesByObject();
        var matched = new HashSet<LegacyReferenceInstance>();
        foreach (var instance in instances)
        {
            if (axesByObject.TryGetValue(instance.ObjectId, out var axes) &&
                curvesById.TryGetValue(instance.DefinitionId, out var definition) &&
                MatchesGridDefinition(axes, definition) && matched.Add(instance))
                yield return new(instance, axes);
        }
    }

    /// <summary>Matches saved grid axes to placed ZKit line drawables from the same reference cache.</summary>
    /// <param name="instances">The original instance table with the saved affine frames.</param>
    /// <param name="drawables">The ZKit drawable links.</param>
    /// <param name="zkit">The placed ZKit geometry table.</param>
    /// <returns>Verified drawable instances with the original local axes and their saved frames, in drawable order.</returns>
    /// <remarks>Accepts only complete line-only matches. The drawable key must be the one-based instance ordinal
    /// with matching object, material and layer. Transformed axis endpoints must equal the saved float offsets.</remarks>
    public IEnumerable<LegacyReferenceGridPlacement> ResolveZKitGridPlacements(LegacyReferenceInstancesDocument instances,
        LegacyReferenceDrawablesDocument drawables, LegacyReferenceZKitDocument zkit)
    {
        ArgumentNullException.ThrowIfNull(instances);
        ArgumentNullException.ThrowIfNull(drawables);
        ArgumentNullException.ThrowIfNull(zkit);
        if (GridAxes.Count == 0) yield break;

        var axesByObject = GridAxesByObject();
        var meshes = ZKitLineMeshes(zkit);
        foreach (var link in drawables.Links)
        {
            if (link.Id == 0 || link.Id > instances.Instances.Count ||
                !axesByObject.TryGetValue(link.ObjectId, out var axes) || !meshes.TryGetValue(link.Id, out var mesh))
                continue;

            var frame = instances.Instances[(int)link.Id - 1];
            if (frame.ObjectId != link.ObjectId || frame.MaterialId != link.MaterialId || frame.LayerId != link.LayerId ||
                mesh.LineVertexIndices.Count != 2L * axes.Count)
                continue;

            var offsets = ReadZKitLineOffsets(mesh);
            var placedAxes = axes.Select(axis => new TrimBimLineSegment(PlaceOffset(axis.Start), PlaceOffset(axis.End)));
            if (MatchesGridLines(offsets, placedAxes))
                yield return new(link.AsPlacedInstance(), axes) { AxisPlacement = frame };

            ModelVector3D PlaceOffset(ModelVector3D point)
            {
                double x = point.X * MetresPerMillimetre, y = point.Y * MetresPerMillimetre, z = point.Z * MetresPerMillimetre;
                return new(
                    (float)(frame.AxisX.X * x + frame.AxisY.X * y + frame.AxisZ.X * z + frame.Origin.X - mesh.Origin.X),
                    (float)(frame.AxisX.Y * x + frame.AxisY.Y * y + frame.AxisZ.Y * z + frame.Origin.Y - mesh.Origin.Y),
                    (float)(frame.AxisX.Z * x + frame.AxisY.Z * y + frame.AxisZ.Z * z + frame.Origin.Z - mesh.Origin.Z));
            }
        }
    }

    private static Dictionary<uint, LegacyReferenceZKitMesh> ZKitLineMeshes(LegacyReferenceZKitDocument zkit) =>
        zkit.Meshes.Where(mesh => mesh.TriangleCornerIndices.Count == 0 && mesh.LineVertexIndices.Count > 0)
            .ToDictionary(mesh => mesh.Id);

    private static IEnumerable<TrimBimLineSegment> ReadZKitLineOffsets(LegacyReferenceZKitMesh mesh)
    {
        for (int index = 0; index < mesh.LineVertexIndices.Count; index += 2)
            yield return new(mesh.Vertices[mesh.LineVertexIndices[index]], mesh.Vertices[mesh.LineVertexIndices[index + 1]]);
    }

    private Dictionary<uint, IReadOnlyList<LegacyReferenceGridAxis>> GridAxesByObject() =>
        GridAxes.GroupBy(axis => axis.ObjectId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<LegacyReferenceGridAxis>)group.ToList().AsReadOnly());

    private static bool MatchesGridDefinition(IReadOnlyList<LegacyReferenceGridAxis> axes, LegacyReferenceCurveSet definition)
    {
        if (definition.EnvelopeRadius.HasValue || definition.Arcs.Count != 0 || definition.Segments.Count != axes.Count)
            return false;

        var lines = definition.Segments.Select(segment =>
            new TrimBimLineSegment(GridMatchPoint(segment.Start, 1), GridMatchPoint(segment.End, 1)));
        var scaledAxes = axes.Select(axis => new TrimBimLineSegment(
            GridMatchPoint(axis.Start, MetresPerMillimetre), GridMatchPoint(axis.End, MetresPerMillimetre)));
        return MatchesGridLines(lines, scaledAxes);
    }

    private static bool MatchesGridLines(IEnumerable<TrimBimLineSegment> lines, IEnumerable<TrimBimLineSegment> axes)
    {
        var segments = new HashSet<TrimBimLineSegment>();
        foreach (var segment in lines)
            if (segment.Start == segment.End || segments.Contains(new(segment.End, segment.Start)) || !segments.Add(segment))
                return false;

        foreach (var axis in axes)
            if (!segments.Remove(axis) && !segments.Remove(new(axis.End, axis.Start)))
                return false;

        return segments.Count == 0;
    }

    private static ModelVector3D GridMatchPoint(ModelVector3D point, double metresPerUnit) =>
        new(Math.Round(point.X * metresPerUnit, 9), Math.Round(point.Y * metresPerUnit, 9),
            Math.Round(point.Z * metresPerUnit, 9));
}
