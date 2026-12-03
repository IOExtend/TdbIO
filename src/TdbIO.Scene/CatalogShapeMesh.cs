using IOScene;

namespace TdbIO.Scene;

internal sealed class CatalogShapeMesh(List<Vector3d> vertices, List<Vector3d> normals, List<int> indices, bool closed)
{
    private readonly IReadOnlyList<int> meshIndices = indices.AsReadOnly();

    internal bool IsClosed => closed;

    internal static CatalogShapeMesh? Create(ShapeGeometryDocument shape)
    {
        Vector3d[] points = shape.Points.Select(p => ToVector(p) * SectionExtrusionFrame.MetresPerMillimetre).ToArray();
        var vertices = new List<Vector3d>();
        var normals = new List<Vector3d>();
        var indices = new List<int>();
        foreach (var face in shape.Faces)
        {
            int[] outer = ReadLoop(face.OuterLoop);
            if (outer.Length < 3)
                return null;
            Vector3d origin = points[outer[0]];
            Vector3d area = Vector3d.Zero;
            for (int i = 1; i + 1 < outer.Length; i++)
                area += Vector3d.Cross(points[outer[i]] - origin, points[outer[i + 1]] - origin);
            Vector3d normal = area.Normalized();
            if (normal == Vector3d.Zero)
                return null;

            var loops = new List<int[]> { outer };
            foreach (var hole in face.InnerLoops)
            {
                int[] ring = ReadLoop(hole);
                if (ring.Length < 3)
                    return null;
                loops.Add(ring);
            }
            if (!PlaneCutCap.AppendShapeFace(points, normal, loops, vertices, normals, indices))
                return null;
        }
        if (indices.Count == 0)
            return null;

        // Some catalog geometries are open surfaces. Keep their triangles but do not use solid booleans.
        var edges = new HashSet<(Vector3d, Vector3d)>();
        for (int i = 0; i < indices.Count; i += 3)
        {
            var a = vertices[indices[i]];
            var b = vertices[indices[i + 1]];
            var c = vertices[indices[i + 2]];
            if (!edges.Add((a, b)) || !edges.Add((b, c)) || !edges.Add((c, a)))
                return new(vertices, normals, indices, closed: false);
        }
        return new(vertices, normals, indices, edges.All(edge => edges.Contains((edge.Item2, edge.Item1))));

        int[] ReadLoop(IReadOnlyList<int> source)
        {
            var ring = new List<int>(source.Count);
            foreach (int i in source)
                if (ring.Count == 0 || points[ring[^1]] != points[i]) ring.Add(i);
            if (ring.Count > 1 && points[ring[0]] == points[ring[^1]])
                ring.RemoveAt(ring.Count - 1);
            return ring.ToArray();
        }
    }

    internal SceneGeometry Place(int id, ModelShapePlacement placement)
    {
        Vector3d origin = ToVector(placement.Origin) * SectionExtrusionFrame.MetresPerMillimetre;
        return new SceneGeometry
        {
            Id = id,
            Topology = SceneTopology.Triangles,
            Vertices = vertices.Select(p => origin + Rotate(p)).ToArray(),
            Normals = normals.Select(Rotate).ToArray(),
            Indices = meshIndices,
        };

        Vector3d Rotate(Vector3d vector) =>
            ToVector(placement.ToModelDirection(new(vector.X, vector.Y, vector.Z)));
    }

    private static Vector3d ToVector(ModelVector3D p) => new(p.X, p.Y, p.Z);
}
