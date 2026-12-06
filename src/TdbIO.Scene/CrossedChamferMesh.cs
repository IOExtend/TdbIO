using IOScene;

namespace TdbIO.Scene;

internal static class CrossedChamferMesh
{
    internal static SceneGeometry? Create(int id, Vector3d[] top, Vector3d[] bottom, Vector3d normal,
        int otherEdge, double fraction)
    {
        var (firstTop, secondTop) = Split(top, otherEdge, fraction);
        var (firstBottom, secondBottom) = Split(bottom, otherEdge, fraction);
        double firstArea = SignedArea(firstTop, normal), secondArea = SignedArea(secondTop, normal);
        if (!(firstArea * secondArea < 0) || firstArea + secondArea == 0 ||
            ExtrusionMesh.Create(id, firstTop, firstBottom, normal) is not { } first ||
            ExtrusionMesh.Create(id, secondTop, secondBottom, normal) is not { } second)
            return null;

        // The smaller loop winds against the full cap. Preserve its orientation in the signed solid.
        bool reverseFirst = Math.Abs(firstArea) < Math.Abs(secondArea);
        var indices = new List<int>(first.Indices.Count + second.Indices.Count);
        AppendTriangles(first, 0, reverseFirst);
        AppendTriangles(second, first.Vertices.Count, !reverseFirst);
        return new SceneGeometry
        {
            Id = id,
            Topology = SceneTopology.Triangles,
            Vertices = first.Vertices.Concat(second.Vertices).ToArray(),
            Normals = first.Normals!.Select(n => reverseFirst ? -n : n)
                .Concat(second.Normals!.Select(n => reverseFirst ? n : -n)).ToArray(),
            Indices = indices,
        };

        void AppendTriangles(SceneGeometry mesh, int offset, bool reverse)
        {
            for (int i = 0; i < mesh.Indices.Count; i += 3)
            {
                indices.Add(offset + mesh.Indices[i]);
                indices.Add(offset + mesh.Indices[i + (reverse ? 2 : 1)]);
                indices.Add(offset + mesh.Indices[i + (reverse ? 1 : 2)]);
            }
        }
    }

    private static (Vector3d[] First, Vector3d[] Second) Split(Vector3d[] ring, int otherEdge, double fraction)
    {
        var intersection = ring[0] + (ring[1] - ring[0]) * fraction;
        return ([intersection, .. ring.AsSpan(1, otherEdge)], [intersection, .. ring.AsSpan(otherEdge + 1), ring[0]]);
    }

    private static double SignedArea(Vector3d[] vertices, Vector3d normal)
    {
        var origin = vertices[0];
        double area = 0;
        for (int i = 1; i + 1 < vertices.Length; i++)
            area += Vector3d.Dot(Vector3d.Cross(vertices[i] - origin, vertices[i + 1] - origin), normal);
        return area / 2;
    }
}
