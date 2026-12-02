using Clipper2Lib;

namespace TdbIO.Scene;

internal static class PolygonCapTriangulation
{
    internal static int[]? TriangulateCap(Paths64 rings, Int128 remainingArea)
    {
        var nodes = new Dictionary<Point64, int>();
        foreach (Point64 p in rings.SelectMany(path => path))
        {
            // A shared or repeated vertex would pinch the closed boundary.
            if (!nodes.TryAdd(p, nodes.Count)) return null;
        }
        if (Clipper.Triangulate(rings, out Paths64 triangles, useDelaunay: false) != TriangulateResult.success)
            return null;

        var edges = new HashSet<(int Start, int End)>();
        var indices = new List<int>(triangles.Count * 3);
        Int128 capArea = 0;
        foreach (var triangle in triangles)
        {
            if (triangle.Count != 3 || !nodes.TryGetValue(triangle[0], out int a) ||
                !nodes.TryGetValue(triangle[1], out int b) || !nodes.TryGetValue(triangle[2], out int c))
                return null;
            Int128 area = TwiceArea(triangle);
            if (area == 0) return null;
            if (area < 0) (b, c) = (c, b);
            capArea += Int128.Abs(area);
            if (!edges.Add((a, b)) || !edges.Add((b, c)) || !edges.Add((c, a))) return null;
            indices.AddRange([a, b, c]);
        }
        if (capArea != remainingArea) return null;

        // Every wall edge needs a cap edge. All other cap edges must be paired in reverse.
        int offset = 0;
        foreach (var path in rings)
        {
            for (int i = 0; i < path.Count; i++)
            {
                if (!edges.Remove((offset + i, offset + (i + 1) % path.Count))) return null;
            }
            offset += path.Count;
        }
        return edges.All(edge => edges.Contains((edge.End, edge.Start))) ? indices.ToArray() : null;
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
