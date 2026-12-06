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
            int faceStart = resolved.Count;
            bool hasReversedTriangle = false;
            while (boundary.Count > 0)
            {
                if (index == triangles.Count) break;
                int a = Match(triangles[index]), b = Match(triangles[index + 1]), c = Match(triangles[index + 2]);
                if (a < 0 || b < 0 || c < 0) break;
                double winding = TriangleNormal(source[a], source[b], source[c]).Dot(normal);
                if (winding < 0)
                {
                    if (RestoreStraightBoundaryVertex(source, normal, boundary, resolved, faceStart))
                    {
                        boundary.Clear();
                        break;
                    }
                    hasReversedTriangle = true;
                }
                else if (!(winding > 0)) break;

                AccumulateBoundaryEdge(boundary, a, b);
                AccumulateBoundaryEdge(boundary, b, c);
                AccumulateBoundaryEdge(boundary, c, a);
                resolved.Add(a);
                resolved.Add(b);
                resolved.Add(c);
                index += 3;
                SkipCollapsedTriangles();
            }

            if (boundary.Count > 0 && !RestoreStraightBoundaryVertex(source, normal, boundary, resolved, faceStart))
                return null;
            if (hasReversedTriangle && !RepairPlanarTriangleWinding(source, normal, resolved, faceStart))
                return null;

            void AppendRing(IReadOnlyList<int> ring, bool reverse)
            {
                for (int i = 0; i < ring.Count; i++)
                {
                    int a = ring[i], b = ring[(i + 1) % ring.Count];
                    faceVertices.Add(a);
                    if (reverse) AccumulateBoundaryEdge(boundary, a, b);
                    else AccumulateBoundaryEdge(boundary, b, a);
                }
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

    private static bool RepairPlanarTriangleWinding(IReadOnlyList<ModelVector3D> vertices, ModelVector3D normal,
        List<int> triangles, int faceStart)
    {
        var edges = new Dictionary<(int From, int To), int>();
        for (int start = faceStart; start < triangles.Count; start += 3)
        {
            for (int i = 0; i < 3; i++)
            {
                var edge = (triangles[start + i], triangles[start + (i + 1) % 3]);
                int opposite = start + (i + 2) % 3;
                if (!edges.TryAdd(edge, opposite)) edges[edge] = -1;
            }
        }

        var repaired = new HashSet<int>();
        for (int start = faceStart; start < triangles.Count; start += 3)
        {
            if (Winding(triangles[start], triangles[start + 1], triangles[start + 2]) > 0) continue;
            (int A, int B, int C, int D, int Neighbor)? replacement = null;
            for (int i = 0; i < 3; i++)
            {
                int a = triangles[start + i], b = triangles[start + (i + 1) % 3], c = triangles[start + (i + 2) % 3];
                if (edges.GetValueOrDefault((a, b), -1) < 0 ||
                    !edges.TryGetValue((b, a), out int opposite) || opposite < 0)
                    continue;
                int neighbor = opposite - opposite % 3;
                if (neighbor == start || repaired.Contains(neighbor)) continue;
                int d = triangles[opposite];
                if (edges.ContainsKey((c, d)) || edges.ContainsKey((d, c)) ||
                    !OnSameCoordinatePlane(vertices[a], vertices[b], vertices[c], vertices[d]) ||
                    !(Winding(b, a, d) > 0) || !(Winding(a, d, c) > 0) || !(Winding(d, b, c) > 0))
                    continue;
                if (replacement.HasValue) return false;
                replacement = (a, b, c, d, neighbor);
            }

            if (replacement is not { } flip) return false;
            var (first, second, third, fourth, adjacent) = flip;

            // Flip the shared diagonal of a folded pair while retaining its directed boundary and UV vertices.
            triangles[start] = first;
            triangles[start + 1] = fourth;
            triangles[start + 2] = third;
            triangles[adjacent] = fourth;
            triangles[adjacent + 1] = second;
            triangles[adjacent + 2] = third;
            edges.Add((third, fourth), -1);
            edges.Add((fourth, third), -1);
            repaired.Add(start);
            repaired.Add(adjacent);
        }

        return true;

        double Winding(int a, int b, int c) => TriangleNormal(vertices[a], vertices[b], vertices[c]).Dot(normal);
    }

    private static bool OnSameCoordinatePlane(ModelVector3D a, ModelVector3D b, ModelVector3D c, ModelVector3D d) =>
        (a.X == b.X && a.X == c.X && a.X == d.X) ||
        (a.Y == b.Y && a.Y == c.Y && a.Y == d.Y) ||
        (a.Z == b.Z && a.Z == c.Z && a.Z == d.Z);

    private static bool RestoreStraightBoundaryVertex(IReadOnlyList<ModelVector3D> vertices, ModelVector3D normal,
        Dictionary<(int First, int Second), int> remaining, List<int> triangles, int faceStart)
    {
        if (remaining.Count != 3 || remaining.Values.Any(count => Math.Abs(count) != 1)) return false;
        var sides = remaining.Select(pair => pair.Value > 0 ? pair.Key : (pair.Key.Second, pair.Key.First)).ToArray();
        var actual = new Dictionary<(int First, int Second), int>();
        for (int i = faceStart; i < triangles.Count; i += 3)
        {
            AccumulateBoundaryEdge(actual, triangles[i], triangles[i + 1]);
            AccumulateBoundaryEdge(actual, triangles[i + 1], triangles[i + 2]);
            AccumulateBoundaryEdge(actual, triangles[i + 2], triangles[i]);
        }

        foreach (var (a, b) in sides)
        {
            var next = Array.Find(sides, edge => edge.Item1 == b);
            int p = next.Item2;
            if (next == default || p == a || p == b || !sides.Contains((p, a)) ||
                actual.GetValueOrDefault((Math.Min(a, b), Math.Max(a, b))) != (a < b ? 1 : -1) ||
                actual.ContainsKey((Math.Min(a, p), Math.Max(a, p))) ||
                actual.ContainsKey((Math.Min(p, b), Math.Max(p, b))) ||
                !IsStrictlyBetween(vertices[a], vertices[p], vertices[b]))
                continue;

            for (int i = faceStart; i < triangles.Count; i += 3)
            {
                for (int j = 0; j < 3; j++)
                {
                    if (triangles[i + j] != a || triangles[i + (j + 1) % 3] != b) continue;
                    int opposite = triangles[i + (j + 2) % 3];
                    if (!(TriangleNormal(vertices[a], vertices[p], vertices[opposite]).Dot(normal) > 0) ||
                        !(TriangleNormal(vertices[p], vertices[b], vertices[opposite]).Dot(normal) > 0))
                        return false;

                    // Preserve the definition UV at the straight-edge vertex omitted by the baked triangles.
                    triangles[i] = a;
                    triangles[i + 1] = p;
                    triangles[i + 2] = opposite;
                    triangles.InsertRange(i + 3, [p, b, opposite]);
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsStrictlyBetween(ModelVector3D start, ModelVector3D point, ModelVector3D end)
    {
        var axis = new ModelVector3D(end.X - start.X, end.Y - start.Y, end.Z - start.Z);
        var fromStart = new ModelVector3D(point.X - start.X, point.Y - start.Y, point.Z - start.Z);
        var fromEnd = new ModelVector3D(point.X - end.X, point.Y - end.Y, point.Z - end.Z);
        return axis.Cross(fromStart) == default && axis.Dot(fromStart) > 0 && axis.Dot(fromEnd) < 0;
    }

    private static void AccumulateBoundaryEdge(Dictionary<(int First, int Second), int> boundary, int a, int b)
    {
        if (a == b) return;
        var edge = a < b ? (a, b) : (b, a);
        int count = boundary.GetValueOrDefault(edge) + (a < b ? 1 : -1);
        if (count == 0) boundary.Remove(edge);
        else boundary[edge] = count;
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
