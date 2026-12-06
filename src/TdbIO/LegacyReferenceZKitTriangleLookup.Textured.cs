namespace TdbIO;

public sealed partial class LegacyReferenceZKitTriangleLookup
{
    private static List<int>? ResolveTexturedTriangles(LegacyReferenceInstance instance, LegacyReferenceMesh definition,
        LegacyReferenceZKitMesh saved, IReadOnlyList<int> triangles)
    {
        var source = definition.Vertices;
        var placed = source.Select(point => PlaceOffset(instance, point, saved.Origin)).ToArray();
        var holes = definition.Polygons.Where(polygon => polygon.OuterContourIndex.HasValue)
            .ToLookup(polygon => polygon.OuterContourIndex.GetValueOrDefault());
        var resolved = new List<int>(triangles.Count);
        int index = 0, face = 0;
        SkipCollapsedTriangles();
        foreach (var outer in definition.Polygons.Where(polygon => !polygon.OuterContourIndex.HasValue))
        {
            if (outer.VertexIndices.Count < 3) return null;
            var normal = RingNormal(source, outer.VertexIndices);
            if (normal == default) return null;

            var boundary = new Dictionary<(int First, int Second), int>();
            var faceVertices = new HashSet<int>();
            AppendRing(outer.VertexIndices, false);
            foreach (var hole in holes[face++])
                AppendRing(hole.VertexIndices, RingNormal(source, hole.VertexIndices).Dot(normal) > 0);
            if (boundary.Count == 0) return null;

            // Baked triangles follow the source contour order. Close each directed boundary before advancing.
            var matches = new Dictionary<int, int>();
            while (boundary.Count > 0)
            {
                if (index == triangles.Count) return null;
                int a = Match(triangles[index]), b = Match(triangles[index + 1]), c = Match(triangles[index + 2]);
                if (a < 0 || b < 0 || c < 0 ||
                    !(TriangleNormal(source[a], source[b], source[c]).Dot(normal) > 0))
                    return null;

                AddEdge(a, b);
                AddEdge(b, c);
                AddEdge(c, a);
                resolved.Add(a);
                resolved.Add(b);
                resolved.Add(c);
                index += 3;
                SkipCollapsedTriangles();
            }

            void AppendRing(IReadOnlyList<int> ring, bool reverse)
            {
                for (int i = 0; i < ring.Count; i++)
                {
                    int a = ring[i], b = ring[(i + 1) % ring.Count];
                    faceVertices.Add(a);
                    if (reverse) AddEdge(a, b);
                    else AddEdge(b, a);
                }
            }

            void AddEdge(int a, int b)
            {
                if (a == b) return;
                var edge = a < b ? (a, b) : (b, a);
                int count = boundary.GetValueOrDefault(edge) + (a < b ? 1 : -1);
                if (count == 0) boundary.Remove(edge);
                else boundary[edge] = count;
            }

            int Match(int vertex)
            {
                if (matches.TryGetValue(vertex, out int match)) return match;
                match = -1;
                var actual = saved.Vertices[vertex];
                foreach (int candidate in faceVertices)
                {
                    var point = placed[candidate];
                    if (!MatchesCoordinate(point.X, actual.X) || !MatchesCoordinate(point.Y, actual.Y) ||
                        !MatchesCoordinate(point.Z, actual.Z))
                        continue;
                    if (match >= 0) return -1;
                    match = candidate;
                }

                matches.Add(vertex, match);
                return match;
            }
        }

        return index == triangles.Count ? resolved : null;

        void SkipCollapsedTriangles()
        {
            while (index < triangles.Count && TriangleNormal(saved.Vertices[triangles[index]],
                saved.Vertices[triangles[index + 1]], saved.Vertices[triangles[index + 2]]) == default)
                index += 3;
        }
    }

    private static ModelVector3D RingNormal(IReadOnlyList<ModelVector3D> vertices, IReadOnlyList<int> ring)
    {
        if (ring.Count < 3) return default;
        ModelVector3D normal = default, origin = vertices[ring[0]];
        for (int i = 1; i + 1 < ring.Count; i++)
        {
            var triangle = TriangleNormal(origin, vertices[ring[i]], vertices[ring[i + 1]]);
            normal = new(normal.X + triangle.X, normal.Y + triangle.Y, normal.Z + triangle.Z);
        }
        return normal;
    }
}
