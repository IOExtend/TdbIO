using IOScene;

namespace TdbIO.Scene;

internal static class PlaneCutMesh
{
    private const double PlaneToleranceMetres = 1e-9;

    internal static SceneGeometry? Apply(SceneGeometry mesh, IReadOnlyList<ModelPlaneOperation> operations)
    {
        foreach (var operation in operations)
        {
            if (operation.IsFitting) continue;
            var normal = new Vector3d(operation.Normal.X, operation.Normal.Y, operation.Normal.Z);
            var origin = new Vector3d(operation.Origin.X, operation.Origin.Y, operation.Origin.Z)
                * SectionExtrusionFrame.MetresPerMillimetre;
            if (TryClip(mesh, origin, normal, out var clipped, out _))
            {
                if (clipped is null) return null;
                mesh = clipped;
            }
        }
        return mesh;
    }

    internal static bool TryClip(SceneGeometry mesh, Vector3d origin, Vector3d normal, out SceneGeometry? result,
        out int firstCapIndex, bool allowUnroundedCap = false)
    {
        if (mesh.Normals is { } normals)
            return new ClipBuilder(mesh, normals, origin, normal).TryClip(out result, out firstCapIndex, allowUnroundedCap);
        result = null;
        firstCapIndex = -1;
        return false;
    }

    private readonly record struct Corner(int Point, Vector3d Normal);

    private sealed class ClipBuilder(SceneGeometry mesh, IReadOnlyList<Vector3d> normals, Vector3d origin, Vector3d normal)
    {
        private readonly List<Vector3d> points = [];
        private readonly List<double> distances = [];
        private readonly Dictionary<(int, int), int> intersections = [];
        private readonly HashSet<(int Start, int End)> boundary = [];
        private readonly List<Vector3d> vertices = [];
        private readonly List<Vector3d> vertexNormals = [];
        private readonly List<int> indices = [];

        internal bool TryClip(out SceneGeometry? output, out int firstCapIndex, bool allowUnroundedCap)
        {
            output = mesh;
            firstCapIndex = -1;
            var pointIds = new Dictionary<Vector3d, int>();
            var ids = new int[mesh.Vertices.Count];
            for (int i = 0; i < ids.Length; i++)
            {
                Vector3d point = mesh.Vertices[i];
                if (!pointIds.TryGetValue(point, out int id))
                {
                    double distance = Vector3d.Dot(point - origin, normal);
                    if (!double.IsFinite(distance)) return false;
                    id = points.Count;
                    pointIds.Add(point, id);
                    if (Math.Abs(distance) <= PlaneToleranceMetres)
                    {
                        point -= normal * distance;
                        distance = 0;
                    }
                    points.Add(point);
                    distances.Add(distance);
                }
                ids[i] = id;
            }
            if (distances.All(d => d <= 0)) return true;
            if (distances.All(d => d >= 0))
            {
                output = null;
                return true;
            }

            Span<Corner> triangle = stackalloc Corner[3];
            Span<Corner> polygon = stackalloc Corner[4];
            for (int i = 0; i < mesh.Indices.Count; i += 3)
            {
                for (int j = 0; j < triangle.Length; j++)
                {
                    int vertex = mesh.Indices[i + j];
                    triangle[j] = new(ids[vertex], normals[vertex]);
                }
                if (distances[triangle[0].Point] == 0 && distances[triangle[1].Point] == 0 &&
                    distances[triangle[2].Point] == 0 && Vector3d.Dot(triangle[0].Normal, normal) <= 0)
                    continue;
                if (!AppendPolygon(polygon[..ClipTriangle(triangle, polygon)])) return false;
            }
            firstCapIndex = indices.Count;
            if (!PlaneCutCap.Append(points, normal, boundary, vertices, vertexNormals, indices, allowUnroundedCap))
                return false;

            output = indices.Count == 0 ? null : new SceneGeometry
            {
                Id = mesh.Id,
                Topology = SceneTopology.Triangles,
                Vertices = vertices,
                Normals = vertexNormals,
                Indices = indices,
            };
            return true;
        }

        private int ClipTriangle(ReadOnlySpan<Corner> triangle, Span<Corner> result)
        {
            int count = 0;
            Corner previous = triangle[^1];
            foreach (Corner current in triangle)
            {
                double d0 = distances[previous.Point], d1 = distances[current.Point];
                if ((d0 < 0 && d1 > 0) || (d0 > 0 && d1 < 0))
                    result[count++] = Crossing(previous, current);
                if (d1 <= 0)
                    result[count++] = current;
                previous = current;
            }
            return count;
        }

        private Corner Crossing(Corner a, Corner b)
        {
            double d0 = distances[a.Point], d1 = distances[b.Point];
            double fraction = d0 / (d0 - d1);
            // Neighbouring triangles can store their own normals at a shared edge.
            // Interpolate those normals separately, while sharing the exact position.
            var edge = a.Point < b.Point ? (a.Point, b.Point) : (b.Point, a.Point);
            if (!intersections.TryGetValue(edge, out int id))
            {
                id = points.Count;
                Vector3d point = points[a.Point] + (points[b.Point] - points[a.Point]) * fraction;
                point -= normal * Vector3d.Dot(point - origin, normal);
                points.Add(point);
                distances.Add(0);
                intersections.Add(edge, id);
            }
            Vector3d interpolated = (a.Normal + (b.Normal - a.Normal) * fraction).Normalized();
            return new(id, interpolated == Vector3d.Zero ? a.Normal : interpolated);
        }

        private bool AppendPolygon(ReadOnlySpan<Corner> polygon)
        {
            if (polygon.Length < 3) return true;
            int start = vertices.Count;
            for (int i = 0; i < polygon.Length; i++)
            {
                Corner a = polygon[i], b = polygon[(i + 1) % polygon.Length];
                vertices.Add(points[a.Point]);
                vertexNormals.Add(a.Normal);
                if (a.Point != b.Point && distances[a.Point] == 0 && distances[b.Point] == 0 &&
                    !boundary.Remove((b.Point, a.Point)) && !boundary.Add((a.Point, b.Point)))
                    return false;
            }
            for (int i = 1; i + 1 < polygon.Length; i++)
                indices.AddRange([start, start + i, start + i + 1]);
            return true;
        }
    }
}
