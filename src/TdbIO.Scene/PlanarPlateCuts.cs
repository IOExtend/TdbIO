using Clipper2Lib;
using IOScene;

namespace TdbIO.Scene;

internal static class PlanarPlateCuts
{
    private const double GridUnitsPerMetre = 100_000_000;
    // Keep the clipping grid well below the range where intersection precision degrades.
    private const double MaxGridCoordinate = 1e13;
    private const double DepthToleranceMetres = 1e-8;

    // A successful result with no mesh means the cuts removed the entire plate.
    internal static bool TryCreate(int id, Vector3d[] top, Vector3d[] bottom, Vector3d normal,
        IReadOnlyList<ModelPartGeometryOperation> operations, out SceneGeometry? mesh)
    {
        mesh = null;
        Vector3d along = Vector3d.Cross(Vector3d.Cross(normal, top[1] - top[0]), normal);
        double length = double.Hypot(double.Hypot(along.X, along.Y), along.Z);
        if (!(length > 0) || !double.IsFinite(length)) return false;

        Vector3d origin = top[0];
        Vector3d x = along * (1 / length), y = Vector3d.Cross(normal, x);
        double bottomDepth = Vector3d.Dot(bottom[0] - origin, normal);
        var tools = new Paths64();
        foreach (var operation in operations)
        {
            if (!operation.IsCut || operation.Operand.CenteredPlateGeometry is not { Arcs.Count: 0 } cutter ||
                IntersectBothFaces(cutter, origin, normal, bottomDepth) is not { } footprint ||
                Project(footprint) is not { } path)
                continue;
            // With NonZero fill, overlapping cutters of either stored winding must subtract their union.
            if (TwiceArea(path) < 0) path.Reverse();
            tools.Add(path);
        }
        if (tools.Count == 0 || Project(top) is not { } subject) return false;

        var clipper = new Clipper64 { PreserveCollinear = false };
        clipper.AddSubject([subject]);
        clipper.AddClip(tools);
        var remaining = new Paths64();
        if (!clipper.Execute(ClipType.Difference, FillRule.NonZero, remaining)) return false;
        if (remaining.Count == 0) return true;

        Int128 remainingArea = 0;
        foreach (var path in remaining)
            remainingArea += TwiceArea(path);
        if (remainingArea <= 0 || remainingArea >= Int128.Abs(TwiceArea(subject))) return false;
        if (TriangulateCap(remaining, remainingArea) is not { } capIndices)
            return false;

        Vector3d[] cap = remaining.SelectMany(path => path).Select(point =>
            origin + x * (point.X / GridUnitsPerMetre) + y * (point.Y / GridUnitsPerMetre)).ToArray();
        Vector3d[] lower = cap.Select(point => point + normal * bottomDepth).ToArray();
        mesh = ExtrusionMesh.Assemble(id, cap, lower, normal, remaining.Select(path => path.Count).ToArray(), capIndices);
        return mesh is not null;

        Path64? Project(Vector3d[] points)
        {
            var path = new Path64(points.Length);
            foreach (Vector3d p in points)
            {
                double u = Vector3d.Dot(p - origin, x) * GridUnitsPerMetre;
                double v = Vector3d.Dot(p - origin, y) * GridUnitsPerMetre;
                if (!(Math.Abs(u) <= MaxGridCoordinate && Math.Abs(v) <= MaxGridCoordinate)) return null;
                path.Add(new((long)Math.Round(u), (long)Math.Round(v)));
            }
            var ring = path.Select(point => new Vector2d(point.X, point.Y)).ToArray();
            return TwiceArea(path) != 0 && PlateBoundaryTriangulation.HasUsableRing(ring) ? path : null;
        }
    }

    private static Vector3d[]? IntersectBothFaces(ModelPlateGeometry cutter, Vector3d origin,
        Vector3d normal, double bottomDepth)
    {
        const double parallelTolerance = 1e-10;
        ModelVector3D n = cutter.Normal;
        Vector3d cross = Vector3d.Cross(normal, new(n.X, n.Y, n.Z));
        if (!(Vector3d.Dot(cross, cross) <= parallelTolerance * parallelTolerance)) return null;

        var footprint = new Vector3d[cutter.PositiveFace.Count];
        for (int i = 0; i < footprint.Length; i++)
        {
            Vector3d a = Metres(cutter.PositiveFace[i]), b = Metres(cutter.NegativeFace[i]);
            double da = Vector3d.Dot(a - origin, normal), db = Vector3d.Dot(b - origin, normal);
            if (!(Math.Min(da, db) < bottomDepth - DepthToleranceMetres && Math.Max(da, db) > DepthToleranceMetres))
                return null;
            footprint[i] = a + (b - a) * (-da / (db - da));
        }
        return footprint;

        static Vector3d Metres(ModelVector3D p) => new(p.X * 0.001, p.Y * 0.001, p.Z * 0.001);
    }

    private static int[]? TriangulateCap(Paths64 rings, Int128 remainingArea)
    {
        var nodes = new Dictionary<Point64, int>();
        foreach (Point64 p in rings.SelectMany(path => path))
        {
            // A shared or repeated vertex would pinch the extruded wall.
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

    private static Int128 TwiceArea(Path64 path)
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
