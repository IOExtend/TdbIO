namespace TdbIO;

public sealed partial class LegacyReferenceZKitTriangleLookup
{
    private static bool RestoreTriangularGap(IReadOnlyList<ModelVector3D> vertices, ModelVector3D normal,
        Dictionary<(int First, int Second), int> remaining, List<int> triangles, int faceStart, Func<int, int, bool> hasSavedEdge)
    {
        if (remaining.Count != 3) return false;
        var next = new Dictionary<int, int>();
        foreach (var ((a, b), count) in remaining)
            if (count is not (1 or -1) || !next.TryAdd(count < 0 ? a : b, count < 0 ? b : a))
                return false;

        int first = next.Keys.First(), second = next[first];
        if (!next.TryGetValue(second, out int third) || !next.TryGetValue(third, out int last) || last != first)
            return false;
        var cross = TriangleNormal(vertices[first], vertices[second], vertices[third]);
        int axis = DominantAxis(normal);
        if (!(cross.Dot(normal) > 0) || !(Coordinate(cross, axis) * Coordinate(normal, axis) > 0)) return false;

        int incident = 0;
        foreach (var (a, b) in next)
        {
            if (FindDirectedEdge(triangles, a, b, faceStart) != -1) return false;
            int opposite = FindDirectedEdge(triangles, b, a, faceStart);
            if (opposite >= 0) incident++;
            else if (opposite != -1 || !hasSavedEdge(a, b)) return false;
        }
        if (incident != 2) return false;

        // Two exposed edges and one recorded contour edge uniquely fix the missing triangle.
        triangles.Add(first);
        triangles.Add(second);
        triangles.Add(third);
        return true;
    }

    private static bool RepairFoldedFans(IReadOnlyList<ModelVector3D> vertices, ModelVector3D normal, List<int> triangles,
        Func<int, int, int, int> readSavedNormal, Func<int, ModelVector3D[], ModelVector3D[], bool> supportsSavedPlane)
    {
        int axis = DominantAxis(normal);
        var completed = new HashSet<int>();
        for (int start = 0; start < triangles.Count; start += 3)
        {
            if (NormalAt(start).Dot(normal) > 0) continue;
            int savedNormal = SavedNormalAt(start);
            if (savedNormal < 0) return false;
            var visited = new HashSet<int> { start };
            while (!(NormalAt(start).Dot(normal) > 0))
            {
                if (FindFlip(start, savedNormal, visited) is not { } flip) return false;
                var (neighbor, first, second) = flip;
                SetTriangle(start, first);
                SetTriangle(neighbor, second);
                visited.Add(neighbor);
            }

            var points = new HashSet<int>();
            var orientations = new List<ModelVector3D>();
            foreach (int offset in visited)
            {
                var cross = NormalAt(offset);
                if (!(Coordinate(cross, axis) * Coordinate(normal, axis) > 0)) return false;
                orientations.Add(cross);
                points.Add(triangles[offset]);
                points.Add(triangles[offset + 1]);
                points.Add(triangles[offset + 2]);
            }
            if (!supportsSavedPlane(savedNormal, points.Order().Select(index => vertices[index]).ToArray(), orientations.ToArray()))
                return false;
            completed.UnionWith(visited);
        }
        return true;

        (int Neighbor, (int A, int B, int C) First, (int A, int B, int C) Second)? FindFlip(
            int start, int savedNormal, HashSet<int> visited)
        {
            (int, (int, int, int), (int, int, int))? flip = null;
            for (int i = 0; i < 3; i++)
            {
                int a = triangles[start + i], b = triangles[start + (i + 1) % 3], c = triangles[start + (i + 2) % 3];
                int other = FindDirectedEdge(triangles, b, a);
                if (other < 0 || FindDirectedEdge(triangles, a, b) < 0) continue;
                int neighbor = other - other % 3;
                if (visited.Contains(neighbor) || completed.Contains(neighbor) ||
                    !(NormalAt(neighbor).Dot(normal) > 0) || SavedNormalAt(neighbor) != savedNormal) continue;
                int d = triangles[other];
                if (FindDirectedEdge(triangles, c, d) != -1 || FindDirectedEdge(triangles, d, c) != -1) continue;
                bool firstForward = TriangleNormal(vertices[a], vertices[d], vertices[c]).Dot(normal) > 0;
                bool secondForward = TriangleNormal(vertices[d], vertices[b], vertices[c]).Dot(normal) > 0;
                if (!firstForward && !secondForward) continue;
                if (flip.HasValue) return null;
                // Keep the unresolved triangle in the original slot while it moves across the fan.
                flip = firstForward && !secondForward ? (neighbor, (d, b, c), (a, d, c)) : (neighbor, (a, d, c), (d, b, c));
            }
            return flip;
        }

        ModelVector3D NormalAt(int offset) =>
            TriangleNormal(vertices[triangles[offset]], vertices[triangles[offset + 1]], vertices[triangles[offset + 2]]);

        int SavedNormalAt(int offset) => readSavedNormal(triangles[offset], triangles[offset + 1], triangles[offset + 2]);

        void SetTriangle(int offset, (int A, int B, int C) triangle)
        {
            triangles[offset] = triangle.A;
            triangles[offset + 1] = triangle.B;
            triangles[offset + 2] = triangle.C;
        }
    }

    // A nonnegative result points to the opposite corner. Distinguish missing and non-manifold edges.
    private static int FindDirectedEdge(IReadOnlyList<int> triangles, int a, int b, int start = 0)
    {
        int opposite = -1;
        for (int offset = start; offset < triangles.Count; offset += 3)
        {
            for (int i = 0; i < 3; i++)
            {
                if (triangles[offset + i] != a || triangles[offset + (i + 1) % 3] != b) continue;
                if (opposite >= 0) return -2;
                opposite = offset + (i + 2) % 3;
            }
        }
        return opposite;
    }
}
