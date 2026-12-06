using Clipper2Lib;
using IOScene;
using static TdbIO.Scene.PolygonCapTriangulation;

namespace TdbIO.Scene;

internal static class TrimBimMeshTriangulation
{
    internal static List<int> TriangulateMesh(Vector3d[] vertices, Vector3d[]? normals,
        IEnumerable<(IEnumerable<int> Indices, int? Parent)> polygons, out int faces, out int skipped)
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
            if (Triangulate(vertices, outer[i], rings) is { } face)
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

    private static int[]? Triangulate(Vector3d[] vertices, int[] outer, IReadOnlyList<int[]>? holes)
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
            return winding == 1 && triangles != null ? triangles.Select(index => outer[index]).ToArray() : null;
        }

        var sourceRings = new[] { outer }.Concat(holes).ToArray();
        var points = PlateBoundaryTriangulation.Project(
            sourceRings.SelectMany(ring => ring).Select(index => vertices[index]).ToArray(), normal);
        double span = points.Max(point => Math.Max(Math.Abs(point.X), Math.Abs(point.Y)));
        if (!double.IsFinite(span) || span == 0) return null;
        const double gridSpan = 1e11;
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
                var node = new Point64((long)Math.Round(point.X / span * gridSpan), (long)Math.Round(point.Y / span * gridSpan));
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
}
