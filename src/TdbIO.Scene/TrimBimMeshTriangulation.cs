using Clipper2Lib;
using IOScene;
using static TdbIO.Scene.PolygonCapTriangulation;

namespace TdbIO.Scene;

internal static class TrimBimMeshTriangulation
{
    internal static List<int> TriangulateMesh(Vector3d[] vertices, Vector3d[]? normals,
        IEnumerable<(IEnumerable<int> Indices, int? Parent)> polygons, out int faces, out int skipped,
        bool recoverRetracedBoundaries = true)
    {
        var outer = new List<int[]>();
        var holes = new Dictionary<int, List<int[]>>();
        foreach (var (indices, parent) in polygons)
        {
            var contour = ContourIndices(indices, vertices);
            if (parent is not int index) outer.Add(contour);
            else
            {
                if (!holes.TryGetValue(index, out var rings)) holes.Add(index, rings = []);
                rings.Add(contour);
            }
        }

        var triangles = new List<int>();
        faces = outer.Count;
        skipped = 0;
        for (int i = 0; i < outer.Count; i++)
        {
            holes.TryGetValue(i, out var rings);
            if (Triangulate(vertices, outer[i], rings, recoverRetracedBoundaries) is { } face)
            {
                if (normals != null) OrientFace(face, vertices, normals, outer[i]);
                triangles.AddRange(face);
            }
            else skipped++;
        }
        return triangles;
    }

    private static int[] ContourIndices(IEnumerable<int> source, Vector3d[] vertices)
    {
        var indices = new List<int>();
        foreach (int index in source)
        {
            if (indices.Count == 0 || vertices[indices[^1]] != vertices[index]) indices.Add(index);
        }
        if (indices.Count > 1 && vertices[indices[^1]] == vertices[indices[0]])
            indices.RemoveAt(indices.Count - 1);
        return indices.ToArray();
    }

    private static void OrientFace(int[] face, Vector3d[] vertices, Vector3d[] normals, int[] contour)
    {
        var expected = Vector3d.Zero;
        foreach (int i in contour) expected += normals[i];
        var actual = Vector3d.Zero;
        for (int i = 0; i < face.Length; i += 3)
        {
            Vector3d origin = vertices[face[i]];
            actual += Vector3d.Cross(vertices[face[i + 1]] - origin, vertices[face[i + 2]] - origin);
        }
        if (Vector3d.Dot(actual, expected) >= 0) return;
        for (int i = 0; i < face.Length; i += 3)
            (face[i + 1], face[i + 2]) = (face[i + 2], face[i + 1]);
    }

    private static int[]? Triangulate(Vector3d[] vertices, int[] outer, IReadOnlyList<int[]>? holes,
        bool recoverRetracedBoundaries)
    {
        if (outer.Length < 3 || holes?.Any(ring => ring.Length < 3) == true) return null;
        var boundary = outer.Select(index => vertices[index]).ToArray();
        Vector3d normal = Vector3d.Zero;
        for (int i = 1; i + 1 < boundary.Length; i++)
            normal += Vector3d.Cross(boundary[i] - boundary[0], boundary[i + 1] - boundary[0]);
        if (normal == Vector3d.Zero) return null;
        if (outer.Length == 3 && holes == null) return [outer[0], outer[1], outer[2]];

        if (holes == null)
        {
            int[]? triangles = PlateBoundaryTriangulation.Triangulate(boundary, normal, out int winding);
            if (winding == 1 && triangles != null)
                return triangles.Select(index => outer[index]).ToArray();
            return recoverRetracedBoundaries
                ? TriangulateRetracedBoundary(PlateBoundaryTriangulation.Project(boundary, normal), outer)
                : null;
        }

        var sourceRings = new[] { outer }.Concat(holes).ToArray();
        var points = PlateBoundaryTriangulation.Project(
            sourceRings.SelectMany(ring => ring).Select(index => vertices[index]).ToArray(), normal);
        double span = points.Max(point => Math.Max(Math.Abs(point.X), Math.Abs(point.Y)));
        if (!double.IsFinite(span) || span == 0) return null;
        var gridRings = new Paths64(sourceRings.Length);
        var sourceIndices = new Dictionary<Point64, int>();
        int offset = 0;
        for (int ring = 0; ring < sourceRings.Length; ring++)
        {
            int[] indices = sourceRings[ring];
            var path = new Path64(indices.Length);
            for (int i = 0; i < indices.Length; i++)
            {
                Vector2d point = points[offset++];
                var node = GridPoint(point, span);
                path.Add(node);
                sourceIndices.TryAdd(node, indices[i]);
            }
            Int128 area = TwiceArea(path);
            if (area == 0) return null;
            if ((area > 0) != (ring == 0))
                path.Reverse();
            gridRings.Add(path);
        }

        Int128 remainingArea = TwiceArea(gridRings);
        if (remainingArea <= 0) return null;
        int[]? cap = TriangulateCap(gridRings, remainingArea);
        if (cap == null)
        {
            // Clipper may omit collinear boundary points. Remove them explicitly for the edge check.
            var trimmed = new Paths64(gridRings.Select(ring => Clipper.TrimCollinear(ring)));
            if (TwiceArea(trimmed) == remainingArea && TriangulateCap(trimmed, remainingArea) is { } trimmedCap)
            {
                cap = trimmedCap;
                gridRings = trimmed;
            }
            else
            {
                cap = TriangulateCap(gridRings, remainingArea, tessellate: true);
            }
        }
        if (cap == null) return null;
        var meshIndices = gridRings.SelectMany(ring => ring).Select(node => sourceIndices[node]).ToArray();
        return cap.Select(index => meshIndices[index]).ToArray();
    }

    private static int[]? TriangulateRetracedBoundary(Vector2d[] points, int[] indices)
    {
        double span = points.Max(point => Math.Max(Math.Abs(point.X), Math.Abs(point.Y)));
        if (!double.IsFinite(span) || span == 0) return null;

        var ring = new Path64(points.Length);
        var sourceIndices = new Dictionary<Point64, int>();
        for (int i = 0; i < points.Length; i++)
        {
            var point = GridPoint(points[i], span);
            if (!sourceIndices.TryAdd(point, indices[i]) && sourceIndices[point] != indices[i])
                return null;
            ring.Add(point);
        }

        Int128 area = TwiceArea(ring);
        if (area <= 0) return null;
        var boundary = SplitBoundaryEdges(ring, sourceIndices.Keys);
        var clipper = new Clipper64 { PreserveCollinear = true };
        clipper.AddSubject(new Paths64 { boundary });
        var contours = new Paths64();
        if (!clipper.Execute(ClipType.Union, FillRule.NonZero, contours) ||
            contours.SelectMany(contour => contour).Any(node => !sourceIndices.ContainsKey(node)) ||
            !HasSameBoundary(boundary, contours))
            return null;

        // Retain the stored vertices and check every boundary edge of the filled area.
        var triangles = TriangulateCap(contours, area, allowSharedVertices: true, tessellate: true);
        if (triangles == null) return null;
        var meshIndices = contours.SelectMany(contour => contour).Select(node => sourceIndices[node]).ToArray();
        return triangles.Select(index => meshIndices[index]).ToArray();
    }

    private static Path64 SplitBoundaryEdges(Path64 ring, IEnumerable<Point64> nodes)
    {
        var boundary = new Path64(ring.Count);
        for (int i = 0; i < ring.Count; i++)
        {
            Point64 start = ring[i], end = ring[(i + 1) % ring.Count];
            boundary.Add(start);
            long dx = end.X - start.X, dy = end.Y - start.Y;
            Int128 length = Along(end);
            // Make a stored vertex on an edge explicit so retraced segments can cancel.
            boundary.AddRange(nodes.Where(point =>
                ((Int128)dx * (point.Y - start.Y) - (Int128)dy * (point.X - start.X)) == 0 &&
                Along(point) > 0 && Along(point) < length).OrderBy(Along));

            Int128 Along(Point64 point) => (Int128)dx * (point.X - start.X) + (Int128)dy * (point.Y - start.Y);
        }
        return boundary;
    }

    private static bool HasSameBoundary(Path64 boundary, Paths64 contours)
    {
        var remaining = new Dictionary<(Point64 Start, Point64 End), int>();
        Accumulate(boundary, 1);
        foreach (var contour in contours)
            Accumulate(contour, -1);
        return remaining.Values.All(count => count == 0);

        void Accumulate(Path64 path, int sign)
        {
            for (int i = 0; i < path.Count; i++)
            {
                Point64 start = path[i], end = path[(i + 1) % path.Count];
                if (start == end) continue;
                bool forward = start.X < end.X || start.X == end.X && start.Y < end.Y;
                var edge = forward ? (start, end) : (end, start);
                remaining[edge] = remaining.GetValueOrDefault(edge) + (forward ? sign : -sign);
            }
        }
    }

    private static Point64 GridPoint(Vector2d point, double span)
    {
        const double gridSpan = 1e11;
        return new((long)Math.Round(point.X / span * gridSpan), (long)Math.Round(point.Y / span * gridSpan));
    }
}
