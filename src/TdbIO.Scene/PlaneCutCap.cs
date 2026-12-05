using Clipper2Lib;
using IOScene;
using static TdbIO.Scene.PolygonCapTriangulation;

namespace TdbIO.Scene;

internal static class PlaneCutCap
{
    private const double GridUnitsPerMetre = 10_000_000_000;
    private const double MaxGridCoordinate = 1e13;

    internal static bool Append(IReadOnlyList<Vector3d> points, Vector3d normal,
        IReadOnlyCollection<(int Start, int End)> boundary,
        List<Vector3d> vertices, List<Vector3d> normals, List<int> indices, bool forPrismWall = false)
    {
        if (boundary.Count == 0) return true;
        if (TraceLoops(boundary) is not { } loops) return false;
        int firstVertex = vertices.Count, firstNormal = normals.Count, firstIndex = indices.Count;
        if (AppendOnGrid(points, normal, loops, vertices, normals, indices)) return true;
        if (!forPrismWall) return false;
        if (loops.Count == 1 && AppendUnrounded()) return true;
        ResetOutput();
        // A prism wall is clipped again and its shared edges are subdivided during welding.
        // Omitting the redundant vertices here avoids thin cap triangles along straight chains.
        return AppendOnGrid(points, normal, loops, vertices, normals, indices, preserveSubdivisions: false);

        // A very short edge or nearly collinear corner can change the winding on the clipping grid.
        // A simple loop can be triangulated in its original coordinates without rounding its vertices.
        bool AppendUnrounded()
        {
            Vector3d[] ring = loops[0].Select(i => points[i]).ToArray();
            if (PlateBoundaryTriangulation.Triangulate(ring, normal, out int winding) is not { } triangles || winding != 1)
                return false;
            ResetOutput();
            for (int i = 0; i < triangles.Length; i += 3)
                if (!AppendTriangle(ring[triangles[i]], ring[triangles[i + 1]], ring[triangles[i + 2]],
                        normal, vertices, normals, indices))
                    return false;
            return true;
        }

        void ResetOutput()
        {
            vertices.RemoveRange(firstVertex, vertices.Count - firstVertex);
            normals.RemoveRange(firstNormal, normals.Count - firstNormal);
            indices.RemoveRange(firstIndex, indices.Count - firstIndex);
        }
    }

    internal static bool AppendShapeFace(IReadOnlyList<Vector3d> points, Vector3d normal, List<int[]> loops,
        List<Vector3d> vertices, List<Vector3d> normals, List<int> indices) =>
        AppendOnGrid(points, normal, loops, vertices, normals, indices, forShapeFace: true);

    internal static bool AppendOpeningPatch(IReadOnlyList<Vector3d> points, Vector3d normal,
        IReadOnlyCollection<(int Start, int End)> boundary,
        List<Vector3d> vertices, List<Vector3d> normals, List<int> indices, bool tessellate = false)
    {
        if (TraceLoops(boundary) is not { Count: > 0 } loops) return false;
        int firstVertex = vertices.Count, firstNormal = normals.Count, firstIndex = indices.Count;
        // Retain the original vertices for stitching. Narrow bolt patches can stall Clipper's triangulator.
        if (AppendOnGrid(points, normal, loops, vertices, normals, indices, gridUnitsPerMetre: 100_000_000,
            preferDelaunay: !tessellate, tessellate: tessellate))
            return true;
        if (!tessellate) return false;

        vertices.RemoveRange(firstVertex, vertices.Count - firstVertex);
        normals.RemoveRange(firstNormal, normals.Count - firstNormal);
        indices.RemoveRange(firstIndex, indices.Count - firstIndex);
        // Preserve short boundary edges whose endpoints coincide on the coarser grid.
        return AppendOnGrid(points, normal, loops, vertices, normals, indices, tessellate: true);
    }

    private static bool AppendOnGrid(IReadOnlyList<Vector3d> points, Vector3d normal, List<int[]> loops,
        List<Vector3d> vertices, List<Vector3d> normals, List<int> indices, bool preserveSubdivisions = true,
        bool forShapeFace = false, double gridUnitsPerMetre = GridUnitsPerMetre,
        bool preferDelaunay = false, bool tessellate = false)
    {
        Vector3d origin = points[loops[0][0]];
        Vector3d basis = Math.Abs(normal.X) < 0.9 ? Vector3d.UnitX : Vector3d.UnitY;
        Vector3d x = Vector3d.Cross(basis, normal).Normalized(), y = Vector3d.Cross(normal, x);
        var rings = new Paths64();
        var capPoints = new List<int>();
        var subdivisions = new Dictionary<(int, int), List<int>>();
        var occupied = new Dictionary<Point64, int>();
        bool hasSharedVertices = false;
        foreach (int[] source in loops)
        {
            var loop = new List<int>(source.Length);
            var projected = new List<Point64>(source.Length);
            foreach (int id in source)
            {
                Vector3d p = points[id] - origin;
                double u = Vector3d.Dot(p, x) * gridUnitsPerMetre;
                double v = Vector3d.Dot(p, y) * gridUnitsPerMetre;
                if (!(Math.Abs(u) <= MaxGridCoordinate && Math.Abs(v) <= MaxGridCoordinate))
                    return false;
                var point = new Point64((long)Math.Round(u), (long)Math.Round(v));
                if (!preserveSubdivisions && projected.Count != 0 && projected[^1] == point) continue;
                loop.Add(id);
                projected.Add(point);
            }
            if (!preserveSubdivisions && projected.Count > 1 && projected[0] == projected[^1])
            {
                loop.RemoveAt(loop.Count - 1);
                projected.RemoveAt(projected.Count - 1);
            }
            if (loop.Count < 3) return false;
            for (int i = 0; i < projected.Count; i++)
            {
                if (occupied.TryAdd(projected[i], loop[i])) continue;
                // A stored catalog boundary can visit the common vertex of an outer and inner contour twice.
                if (!forShapeFace || points[occupied[projected[i]]] != points[loop[i]]) return false;
                hasSharedVertices = true;
            }

            Point64[] grid = projected.ToArray();
            List<int> corners = FindCorners(grid);
            var ring = new Path64(corners.Count);
            for (int i = 0; i < corners.Count; i++)
            {
                int a = corners[i], b = corners[(i + 1) % corners.Count];
                ring.Add(grid[a]);
                capPoints.Add(loop[a]);
                if (!preserveSubdivisions) continue;
                int j = (a + 1) % loop.Count;
                if (j == b) continue;

                var chain = new List<int>();
                for (; j != b; j = (j + 1) % loop.Count)
                    chain.Add(loop[j]);
                subdivisions.Add((loop[a], loop[b]), chain);
            }
            rings.Add(ring);
        }

        Int128 area = TwiceArea(rings);
        bool useDelaunay = preferDelaunay || !preserveSubdivisions || (forShapeFace && (hasSharedVertices || rings.Count > 1));
        if (area <= 0 || TriangulateCap(rings, area, useDelaunay, hasSharedVertices, tessellate) is not { } triangles)
            return false;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int a = capPoints[triangles[i]], b = capPoints[triangles[i + 1]], c = capPoints[triangles[i + 2]];
            if (subdivisions.ContainsKey((a, b)) || subdivisions.ContainsKey((b, c)) || subdivisions.ContainsKey((c, a)))
            {
                // Triangulation can omit collinear boundary vertices. Reinsert their
                // edges in a fan so every cap edge has an exact wall counterpart.
                Vector3d center = points[a] + ((points[b] - points[a]) + (points[c] - points[a])) * (1.0 / 3);
                if (!AppendFan(center, a, b) || !AppendFan(center, b, c) || !AppendFan(center, c, a))
                    return false;
            }
            else if (!AppendTriangle(points[a], points[b], points[c], normal, vertices, normals, indices))
            {
                return false;
            }
        }
        return true;

        bool AppendFan(Vector3d center, int first, int last)
        {
            int previous = first;
            if (subdivisions.TryGetValue((first, last), out var chain))
            {
                foreach (int next in chain)
                {
                    if (!AppendTriangle(center, points[previous], points[next], normal, vertices, normals, indices))
                        return false;
                    previous = next;
                }
            }
            return AppendTriangle(center, points[previous], points[last], normal, vertices, normals, indices);
        }

    }

    private static bool AppendTriangle(Vector3d a, Vector3d b, Vector3d c, Vector3d normal,
        List<Vector3d> vertices, List<Vector3d> normals, List<int> indices)
    {
        double area = Vector3d.Dot(Vector3d.Cross(b - a, c - a), normal);
        if (!(area > 0) || !double.IsFinite(area)) return false;
        int start = vertices.Count;
        vertices.AddRange([a, b, c]);
        normals.AddRange([normal, normal, normal]);
        indices.AddRange([start, start + 1, start + 2]);
        return true;
    }

    private static List<int[]>? TraceLoops(IReadOnlyCollection<(int Start, int End)> boundary)
    {
        var next = new Dictionary<int, int>();
        var previous = new HashSet<int>();
        foreach (var edge in boundary)
        {
            if (!next.TryAdd(edge.End, edge.Start) || !previous.Add(edge.Start)) return null;
        }
        var loops = new List<int[]>();
        foreach (int start in next.Keys.Order().ToArray())
        {
            if (!next.ContainsKey(start)) continue;
            var path = new List<int>();
            int current = start;
            do
            {
                path.Add(current);
                if (!next.Remove(current, out current)) return null;
            } while (current != start);
            if (path.Count < 3) return null;
            loops.Add(path.ToArray());
        }
        return loops;
    }

    private static List<int> FindCorners(Point64[] ring)
    {
        var corners = Enumerable.Range(0, ring.Length).ToList();
        bool removed;
        do
        {
            removed = false;
            for (int i = corners.Count - 1; i >= 0 && corners.Count > 3; i--)
            {
                Point64 a = ring[corners[(i + corners.Count - 1) % corners.Count]];
                Point64 b = ring[corners[i]];
                Point64 c = ring[corners[(i + 1) % corners.Count]];
                Point64 edge = c - a, offset = b - a;
                Int128 along = (Int128)edge.X * offset.X + (Int128)edge.Y * offset.Y;
                Int128 length = (Int128)edge.X * edge.X + (Int128)edge.Y * edge.Y;
                if (along <= 0 || along >= length) continue;

                // Rounding the projected endpoints can displace a straight chain by grid units.
                Int128 cross = (Int128)edge.X * offset.Y - (Int128)edge.Y * offset.X;
                if (Int128.Abs(cross) > 2 * (Math.Abs(edge.X) + Math.Abs(edge.Y))) continue;
                corners.RemoveAt(i);
                removed = true;
            }
        } while (removed && corners.Count > 3);
        return corners;
    }
}
