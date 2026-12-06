using Clipper2Lib;
using IOScene;
using LibTessDotNet;

namespace TdbIO.Scene;

internal static class PolygonCapTriangulation
{
    internal static int[]? TriangulateCap(Paths64 rings, Int128 remainingArea, bool useDelaunay = false,
        bool allowSharedVertices = false, bool tessellate = false)
    {
        var nodes = new Dictionary<Point64, int>();
        int index = 0;
        foreach (Point64 p in rings.SelectMany(path => path))
        {
            // Solid caps reject pinches. A catalog face can record the same vertex in more than one boundary.
            if (!nodes.TryAdd(p, index++) && !allowSharedVertices) return null;
        }
        var edges = new HashSet<(int Start, int End)>();
        var indices = new List<int>();
        Int128 capArea = 0;
        if (tessellate)
        {
            // Retain the integer boundary IDs and validate the result on the original grid.
            var tess = new Tess();
            foreach (var ring in rings)
                tess.AddContour(ring.Select(point => new ContourVertex(new Vec3(point.X, point.Y, 0), point)).ToArray());
            tess.Tessellate(WindingRule.NonZero, ElementType.Polygons, 3, normal: new Vec3(0, 0, 1));
            var triangles = new List<(Point64 A, Point64 B, Point64 C)>();
            for (int i = 0; i < tess.Elements.Length; i += 3)
            {
                int a = tess.Elements[i], b = tess.Elements[i + 1], c = tess.Elements[i + 2];
                if ((uint)a >= (uint)tess.VertexCount || (uint)b >= (uint)tess.VertexCount ||
                    (uint)c >= (uint)tess.VertexCount ||
                    tess.Vertices[a].Data is not Point64 p || tess.Vertices[b].Data is not Point64 q ||
                    tess.Vertices[c].Data is not Point64 r)
                    return null;
                triangles.Add((p, q, r));
            }
            if (!AppendTessellatedTriangles(triangles, AddTriangle)) return null;
        }
        else if ((rings.Count == 1 && !useDelaunay) ||
                 (rings.Count > 1 && !allowSharedVertices && rings.All(ring => TwiceArea(ring) > 0)))
        {
            // A cut can expose separate surfaces on the same plane. Keep their contours independent.
            if (rings.Count > 1 && !HaveSeparateInteriors(rings))
                return null;

            foreach (Path64 ring in rings)
            {
                var points = ring.Select(p => new Vector3d(p.X, p.Y, 0)).ToArray();
                if (PlateBoundaryTriangulation.Triangulate(points, Vector3d.UnitZ, out int winding) is not { } cap ||
                    winding != 1)
                    return null;
                for (int i = 0; i < cap.Length; i += 3)
                    if (!AddTriangle(ring[cap[i]], ring[cap[i + 1]], ring[cap[i + 2]])) return null;
            }
        }
        else
        {
            if (Clipper.Triangulate(rings, out Paths64 triangles, useDelaunay) != TriangulateResult.success)
                return null;
            foreach (var triangle in triangles)
                if (triangle.Count != 3 || !AddTriangle(triangle[0], triangle[1], triangle[2])) return null;
        }
        if (capArea != remainingArea) return null;

        // Every wall edge needs a cap edge. All other cap edges must be paired in reverse.
        foreach (var path in rings)
        {
            for (int i = 0; i < path.Count; i++)
            {
                if (!edges.Remove((nodes[path[i]], nodes[path[(i + 1) % path.Count]]))) return null;
            }
        }
        return edges.All(edge => edges.Contains((edge.End, edge.Start))) ? indices.ToArray() : null;

        bool AddTriangle(Point64 first, Point64 second, Point64 third)
        {
            if (!nodes.TryGetValue(first, out int a) || !nodes.TryGetValue(second, out int b) ||
                !nodes.TryGetValue(third, out int c))
                return false;
            Int128 area = TriangleArea(first, second, third);
            if (area == 0) return false;
            if (area < 0) (b, c) = (c, b);
            capArea += Int128.Abs(area);
            if (!edges.Add((a, b)) || !edges.Add((b, c)) || !edges.Add((c, a))) return false;
            indices.AddRange([a, b, c]);
            return true;
        }
    }

    private static bool HaveSeparateInteriors(Paths64 rings)
    {
        var clipper = new Clipper64 { PreserveCollinear = true };
        clipper.AddSubject(rings);
        var union = new Paths64();
        if (!clipper.Execute(ClipType.Union, FillRule.NonZero, union) || union.Count != rings.Count)
            return false;

        // A union with the same directed boundary cannot hide an overlap or an enclosed contour.
        // Compare directed edges so the order of paths and their first vertices are irrelevant.
        var next = new Dictionary<Point64, Point64>();
        foreach (var ring in rings)
            for (int i = 0; i < ring.Count; i++)
                next.Add(ring[i], ring[(i + 1) % ring.Count]);

        foreach (var ring in union)
            for (int i = 0; i < ring.Count; i++)
                if (!next.Remove(ring[i], out Point64 end) || end != ring[(i + 1) % ring.Count])
                    return false;
        return next.Count == 0;
    }

    internal static bool AppendTessellatedTriangles(IReadOnlyList<(Point64 A, Point64 B, Point64 C)> triangles,
        Func<Point64, Point64, Point64, bool> append)
    {
        var subdivisions = new Dictionary<(Point64, Point64), HashSet<Point64>>();
        var facets = new List<(Point64 A, Point64 B, Point64 C)>(triangles.Count);
        foreach (var triangle in triangles)
        {
            if (TriangleArea(triangle.A, triangle.B, triangle.C) != 0)
            {
                facets.Add(triangle);
                continue;
            }

            // A zero-area triangle links a long edge to its subdivisions on the integer grid.
            Point64[] line = [triangle.A, triangle.B, triangle.C];
            Array.Sort(line, ComparePoints);
            if (line[0] == line[1] || line[1] == line[2]) return false;
            if (!subdivisions.TryGetValue((line[0], line[2]), out var middle))
                subdivisions.Add((line[0], line[2]), middle = []);
            middle.Add(line[1]);
        }

        var pending = new Stack<(Point64 A, Point64 B, Point64 C)>();
        foreach (var triangle in facets)
        {
            pending.Push(triangle);
            while (pending.TryPop(out var facet))
            {
                if (SplitEdge(facet.A, facet.B, facet.C) || SplitEdge(facet.B, facet.C, facet.A) ||
                    SplitEdge(facet.C, facet.A, facet.B))
                    continue;
                if (!append(facet.A, facet.B, facet.C)) return false;
            }
        }
        return true;

        bool SplitEdge(Point64 start, Point64 end, Point64 opposite)
        {
            bool forward = ComparePoints(start, end) < 0;
            if (!subdivisions.TryGetValue(forward ? (start, end) : (end, start), out var middle))
                return false;
            var points = middle.ToArray();
            Array.Sort(points, ComparePoints);
            if (!forward) Array.Reverse(points);
            foreach (var point in points)
            {
                pending.Push((start, point, opposite));
                start = point;
            }
            pending.Push((start, end, opposite));
            return true;
        }
    }

    private static Int128 TriangleArea(Point64 a, Point64 b, Point64 c) =>
        ((Int128)b.X - a.X) * ((Int128)c.Y - a.Y) - ((Int128)b.Y - a.Y) * ((Int128)c.X - a.X);

    private static int ComparePoints(Point64 a, Point64 b)
    {
        int byX = a.X.CompareTo(b.X);
        return byX != 0 ? byX : a.Y.CompareTo(b.Y);
    }

    internal static Int128 TwiceArea(Paths64 paths)
    {
        Int128 area = 0;
        foreach (var path in paths)
            area += TwiceArea(path);
        return area;
    }

    internal static Int128 TwiceArea(Path64 path)
    {
        Int128 area = 0;
        for (int i = 0; i < path.Count; i++)
        {
            Point64 a = path[i], b = path[(i + 1) % path.Count];
            area += (Int128)a.X * b.Y - (Int128)a.Y * b.X;
        }
        return area;
    }
}
