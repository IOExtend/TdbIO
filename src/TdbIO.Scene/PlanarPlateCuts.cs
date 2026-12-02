using Clipper2Lib;
using IOScene;

namespace TdbIO.Scene;

internal static partial class PlanarPlateCuts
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
        var footprints = new List<Footprint>();
        foreach (var operation in operations)
        {
            if (operation.IsCut && operation.Operand.CenteredPlateGeometry is { Arcs.Count: 0 } cutter &&
                IntersectBothFaces(cutter, origin, normal, bottomDepth) is { } footprint)
                footprints.Add(footprint);
        }

        if (footprints.Count == 0) return false;
        var plane = new PlatePlane(origin, x, y, normal, bottomDepth);
        if (footprints.Any(f => f.Shift.HasValue) && TryCreateInclined(id, plane, top, footprints, out mesh))
            return true;

        var tools = new Paths64();
        foreach (var footprint in footprints)
        {
            if (!footprint.Shift.HasValue && plane.Project(footprint.Top, GridUnitsPerMetre) is { } path)
                tools.Add(path);
        }
        if (tools.Count == 0 || plane.Project(top, GridUnitsPerMetre, normalizeWinding: false) is not { } subject ||
            Subtract([subject], tools) is not { } remaining)
            return false;
        if (remaining.Count == 0) return true;

        Int128 remainingArea = TwiceArea(remaining);
        if (remainingArea <= 0 || remainingArea >= Int128.Abs(TwiceArea(subject))) return false;
        if (TriangulateCap(remaining, remainingArea) is not { } capIndices)
            return false;

        Vector3d[] cap = remaining.SelectMany(path => path).Select(point =>
            plane.Lift(point, GridUnitsPerMetre)).ToArray();
        Vector3d[] lower = cap.Select(point => point + normal * bottomDepth).ToArray();
        mesh = ExtrusionMesh.Assemble(id, cap, lower, normal, remaining.Select(path => path.Count).ToArray(), capIndices);
        return mesh is not null;
    }

    private static Paths64? Subtract(Paths64 subject, Paths64 tools)
    {
        if (tools.Count == 0) return subject;
        var clipper = new Clipper64 { PreserveCollinear = false };
        clipper.AddSubject(subject);
        clipper.AddClip(tools);
        var remaining = new Paths64();
        return clipper.Execute(ClipType.Difference, FillRule.NonZero, remaining) ? remaining : null;
    }

    private readonly record struct PlatePlane(Vector3d Origin, Vector3d X, Vector3d Y, Vector3d Normal, double BottomDepth)
    {
        internal Vector3d Lift(Point64 point, double scale) =>
            Origin + X * (point.X / scale) + Y * (point.Y / scale);

        internal Point64? ProjectVector(Vector3d v, double scale)
        {
            double u = Vector3d.Dot(v, X) * scale, w = Vector3d.Dot(v, Y) * scale;
            return Math.Abs(u) <= MaxGridCoordinate && Math.Abs(w) <= MaxGridCoordinate
                ? new Point64((long)Math.Round(u), (long)Math.Round(w))
                : null;
        }

        internal Path64? Project(Vector3d[] points, double scale, bool normalizeWinding = true)
        {
            var path = new Path64(points.Length);
            foreach (Vector3d p in points)
            {
                if (ProjectVector(p - Origin, scale) is not { } point) return null;
                path.Add(point);
            }
            var ring = path.Select(point => new Vector2d(point.X, point.Y)).ToArray();
            Int128 area = TwiceArea(path);
            if (area == 0 || !PlateBoundaryTriangulation.HasUsableRing(ring)) return null;
            // With NonZero fill, overlapping cutters of either stored winding must subtract their union.
            if (normalizeWinding && area < 0) path.Reverse();
            return path;
        }
    }

    private sealed record Footprint(Vector3d[] Top, Vector3d? Shift);

    private static Footprint? IntersectBothFaces(ModelPlateGeometry cutter, Vector3d origin,
        Vector3d normal, double bottomDepth)
    {
        const double parallelTolerance = 1e-10;
        ModelVector3D n = cutter.Normal;
        var axis = new Vector3d(n.X, n.Y, n.Z);
        Vector3d cross = Vector3d.Cross(normal, axis);
        double tilt = Vector3d.Dot(cross, cross);
        if (!double.IsFinite(tilt)) return null;
        bool inclined = tilt > parallelTolerance * parallelTolerance;

        var footprint = new Vector3d[cutter.PositiveFace.Count];
        for (int i = 0; i < footprint.Length; i++)
        {
            Vector3d a = Metres(cutter.PositiveFace[i]), b = Metres(cutter.NegativeFace[i]);
            double da = Vector3d.Dot(a - origin, normal), db = Vector3d.Dot(b - origin, normal);
            if (!(Math.Min(da, db) < bottomDepth - DepthToleranceMetres && Math.Max(da, db) > DepthToleranceMetres))
                return null;
            footprint[i] = a + (b - a) * (-da / (db - da));
        }
        Vector3d? shift = inclined
            ? axis * (bottomDepth / Vector3d.Dot(axis, normal)) - normal * bottomDepth
            : null;
        return new(footprint, shift);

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

    private static Int128 TwiceArea(Paths64 paths)
    {
        Int128 area = 0;
        foreach (var path in paths)
            area += TwiceArea(path);
        return area;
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
