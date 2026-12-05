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
            for (int i = 0; i < tess.Elements.Length; i += 3)
            {
                int a = tess.Elements[i], b = tess.Elements[i + 1], c = tess.Elements[i + 2];
                if ((uint)a >= (uint)tess.VertexCount || (uint)b >= (uint)tess.VertexCount ||
                    (uint)c >= (uint)tess.VertexCount ||
                    tess.Vertices[a].Data is not Point64 p || tess.Vertices[b].Data is not Point64 q ||
                    tess.Vertices[c].Data is not Point64 r || !AddTriangle(p, q, r))
                    return null;
            }
        }
        else if (rings.Count == 1 && !useDelaunay)
        {
            // Use bounded ear clipping for a simple ring, including nearly collinear grid edges.
            Path64 ring = rings[0];
            var points = ring.Select(p => new Vector3d(p.X, p.Y, 0)).ToArray();
            if (PlateBoundaryTriangulation.Triangulate(points, Vector3d.UnitZ, out int winding) is not { } cap ||
                winding != 1)
                return null;
            for (int i = 0; i < cap.Length; i += 3)
                if (!AddTriangle(ring[cap[i]], ring[cap[i + 1]], ring[cap[i + 2]])) return null;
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
            Int128 area = ((Int128)second.X - first.X) * ((Int128)third.Y - first.Y)
                - ((Int128)second.Y - first.Y) * ((Int128)third.X - first.X);
            if (area == 0) return false;
            if (area < 0) (b, c) = (c, b);
            capArea += Int128.Abs(area);
            if (!edges.Add((a, b)) || !edges.Add((b, c)) || !edges.Add((c, a))) return false;
            indices.AddRange([a, b, c]);
            return true;
        }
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
