namespace TdbIO;

/// <summary>Matches placed ZKit triangles to the original vertices of legacy reference definitions.</summary>
public sealed class LegacyReferenceZKitTriangleLookup
{
    private readonly ILookup<uint, (LegacyReferenceInstance Instance, uint DrawableId)> instancesByDefinition;
    private readonly Dictionary<uint, LegacyReferenceDrawableLink> linksById;
    private readonly Dictionary<uint, LegacyReferenceZKitMesh> meshesById;

    internal LegacyReferenceZKitTriangleLookup(LegacyReferenceInstancesDocument instances,
        LegacyReferenceDrawablesDocument drawables, LegacyReferenceZKitDocument zkit)
    {
        instancesByDefinition = instances.Instances.Select((instance, index) => (Instance: instance, DrawableId: (uint)index + 1))
            .ToLookup(item => item.Instance.DefinitionId);
        linksById = drawables.Links.ToDictionary(link => link.Id);
        meshesById = zkit.Meshes.ToDictionary(mesh => mesh.Id);
    }

    /// <summary>Resolves triples of zero-based definition vertex indices and their total area in square metres.
    /// Returns null unless all placements match and agree on the nondegenerate triangles.</summary>
    /// <param name="definition">The mesh from the definition table of the same cache.</param>
    public (IReadOnlyList<int> Indices, double SurfaceArea)? ResolveTriangles(LegacyReferenceMesh definition)
    {
        ArgumentNullException.ThrowIfNull(definition.Vertices);
        var vertices = definition.Vertices;
        List<int>? resolved = null;
        double surfaceArea = 0;
        foreach (var (instance, drawableId) in instancesByDefinition[definition.Id])
        {
            if (!linksById.TryGetValue(drawableId, out var link) || link.ObjectId != instance.ObjectId ||
                link.LayerId != instance.LayerId || link.MaterialId != instance.MaterialId ||
                !meshesById.TryGetValue(drawableId, out var saved) || !MatchesDefinition(instance, definition, saved))
                return null;

            var indices = saved.TriangleCornerIndices;
            var candidate = new List<int>(indices.Count);
            double area = 0;
            for (int index = 0; index < indices.Count; index += 3)
            {
                int a = saved.Corners[indices[index]].VertexIndex;
                int b = saved.Corners[indices[index + 1]].VertexIndex;
                int c = saved.Corners[indices[index + 2]].VertexIndex;
                double triangleArea = TriangleArea(vertices[a], vertices[b], vertices[c]);
                if (triangleArea == 0) continue;
                area += triangleArea;
                candidate.Add(a);
                candidate.Add(b);
                candidate.Add(c);
            }

            if (!double.IsFinite(area) || area <= 0 || (resolved != null && !resolved.SequenceEqual(candidate)))
                return null;
            resolved ??= candidate;
            surfaceArea = area;
        }
        return resolved is null ? null : (resolved.AsReadOnly(), surfaceArea);
    }

    private static bool MatchesDefinition(LegacyReferenceInstance instance, LegacyReferenceMesh definition,
        LegacyReferenceZKitMesh saved)
    {
        if (saved.Vertices.Count != definition.Vertices.Count) return false;
        if (MatchesVertices(instance, definition.Vertices, saved, default)) return true;

        // Near the rebased origin, the stored component can be much smaller than the mesh span.
        // Allow one single-precision rounding unit at that span only with corroborating contour indices.
        return saved.FirstEdges.Count + saved.SecondEdges.Count > 0 &&
            MatchesVertices(instance, definition.Vertices, saved, SpanRoundingAllowance(saved.Vertices)) &&
            MatchesContourEdges(definition, saved);
    }

    private static ModelVector3D SpanRoundingAllowance(IReadOnlyList<ModelVector3D> vertices)
    {
        ModelVector3D min = vertices[0], max = min;
        foreach (var vertex in vertices)
        {
            min = new(Math.Min(min.X, vertex.X), Math.Min(min.Y, vertex.Y), Math.Min(min.Z, vertex.Z));
            max = new(Math.Max(max.X, vertex.X), Math.Max(max.Y, vertex.Y), Math.Max(max.Z, vertex.Z));
        }

        double unitRoundoff = Math.ScaleB(1d, -24);
        return new((max.X - min.X) * unitRoundoff, (max.Y - min.Y) * unitRoundoff, (max.Z - min.Z) * unitRoundoff);
    }

    private static bool MatchesContourEdges(LegacyReferenceMesh definition, LegacyReferenceZKitMesh saved)
    {
        if (definition.Polygons is null) return false;
        var edges = new HashSet<(int First, int Second)>();
        var usedVertices = new HashSet<int>();
        foreach (var polygon in definition.Polygons)
        {
            var indices = polygon.VertexIndices;
            for (int i = 0; i < indices.Count; i++)
            {
                int a = indices[i], b = indices[(i + 1) % indices.Count];
                if ((uint)a >= (uint)definition.Vertices.Count || (uint)b >= (uint)definition.Vertices.Count)
                    return false;
                if (a == b) continue;
                usedVertices.Add(a);
                usedVertices.Add(b);
                edges.Add(OrderedEdge(a, b));
            }
        }

        return usedVertices.Count == definition.Vertices.Count &&
            edges.SetEquals(saved.FirstEdges.Concat(saved.SecondEdges)
                .Where(edge => edge.FirstVertexIndex != edge.SecondVertexIndex)
                .Select(edge => OrderedEdge(edge.FirstVertexIndex, edge.SecondVertexIndex)));

        static (int, int) OrderedEdge(int a, int b) => (Math.Min(a, b), Math.Max(a, b));
    }

    private static bool MatchesVertices(LegacyReferenceInstance instance, IReadOnlyList<ModelVector3D> vertices,
        LegacyReferenceZKitMesh saved, ModelVector3D spanRoundingAllowance)
    {
        for (int index = 0; index < vertices.Count; index++)
        {
            var point = vertices[index];
            var actual = saved.Vertices[index];
            if (!Matches(Placed(instance.AxisX.X, instance.AxisY.X, instance.AxisZ.X, instance.Origin.X) - saved.Origin.X, actual.X, spanRoundingAllowance.X) ||
                !Matches(Placed(instance.AxisX.Y, instance.AxisY.Y, instance.AxisZ.Y, instance.Origin.Y) - saved.Origin.Y, actual.Y, spanRoundingAllowance.Y) ||
                !Matches(Placed(instance.AxisX.Z, instance.AxisY.Z, instance.AxisZ.Z, instance.Origin.Z) - saved.Origin.Z, actual.Z, spanRoundingAllowance.Z))
                return false;

            double Placed(double x, double y, double z, double origin) =>
                x * point.X + y * point.Y + z * point.Z + origin;
        }
        return true;

        // ZKit stores float offsets after placement. Allow single-precision rounding and 10 nm near zero.
        static bool Matches(double expected, double stored, double spanRoundingAllowance) =>
            Math.Abs(expected - stored) <= 1e-8 + Math.Max(Math.Abs(stored) * Math.ScaleB(1d, -22), spanRoundingAllowance);
    }

    private static double TriangleArea(ModelVector3D a, ModelVector3D b, ModelVector3D c)
    {
        var ab = new ModelVector3D(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
        var ac = new ModelVector3D(c.X - a.X, c.Y - a.Y, c.Z - a.Z);
        var cross = ab.Cross(ac);
        return Math.Sqrt(cross.Dot(cross)) / 2;
    }
}
