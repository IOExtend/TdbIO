using Clipper2Lib;
using IOScene;
using static TdbIO.Scene.PolygonCapTriangulation;

namespace TdbIO.Scene;

internal static class TrimBimMeshTriangulation
{
    internal static int[]? Triangulate(Vector3d[] vertices, ushort[] outer, IReadOnlyList<ushort[]>? holes)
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
            return winding == 1 && triangles != null ? triangles.Select(index => (int)outer[index]).ToArray() : null;
        }

        var sourceRings = new[] { outer }.Concat(holes).ToArray();
        var points = PlateBoundaryTriangulation.Project(
            sourceRings.SelectMany(ring => ring).Select(index => vertices[index]).ToArray(), normal);
        double span = points.Max(point => Math.Max(Math.Abs(point.X), Math.Abs(point.Y)));
        if (!double.IsFinite(span) || span == 0) return null;
        const double gridSpan = 1e11;
        var gridRings = new Paths64(sourceRings.Length);
        var sourceIndices = new Dictionary<Point64, ushort>();
        int offset = 0;
        for (int ring = 0; ring < sourceRings.Length; ring++)
        {
            ushort[] indices = sourceRings[ring];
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
            if (TwiceArea(trimmed) != remainingArea) return null;
            cap = TriangulateCap(trimmed, remainingArea);
            gridRings = trimmed;
        }
        if (cap == null) return null;
        var meshIndices = gridRings.SelectMany(ring => ring).Select(node => (int)sourceIndices[node]).ToArray();
        return cap.Select(index => meshIndices[index]).ToArray();
    }
}
