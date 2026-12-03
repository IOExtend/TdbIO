using IOScene;

namespace TdbIO.Scene;

internal static class HollowExtrusionMesh
{
    internal static SceneGeometry Create(int id, Vector3d axis,
        Vector3d[] outerStart, Vector3d[] outerEnd, Vector3d[] innerStart, Vector3d[] innerEnd,
        Vector3d[] outerNormals, Vector3d[] innerNormals, Vector3d? startNormal = null, Vector3d? endNormal = null)
    {
        int count = outerStart.Length;
        var vertices = new List<Vector3d>(8 * count);
        var normals = new List<Vector3d>(8 * count);
        var indices = new List<int>(24 * count);
        AppendBand(vertices, normals, indices, outerStart, outerEnd, outerNormals);
        AppendBand(vertices, normals, indices, innerEnd, innerStart, innerNormals);
        AppendBand(vertices, normals, indices, outerEnd, innerEnd, Enumerable.Repeat(endNormal ?? axis, count).ToArray());
        AppendBand(vertices, normals, indices, innerStart, outerStart, Enumerable.Repeat(startNormal ?? -axis, count).ToArray());

        return new SceneGeometry
        {
            Id = id,
            Topology = SceneTopology.Triangles,
            Vertices = vertices,
            Normals = normals,
            Indices = indices,
        };
    }

    internal static void AppendBand(List<Vector3d> vertices, List<Vector3d> normals, List<int> indices,
        Vector3d[] first, Vector3d[] second, Vector3d[] ringNormals)
    {
        int count = first.Length;
        int a = vertices.Count;
        int b = a + count;
        vertices.AddRange(first);
        vertices.AddRange(second);
        normals.AddRange(ringNormals);
        normals.AddRange(ringNormals);

        // At a sharp corner adjacent samples may share a point on one or both rings.
        for (int i = 0; i < count; i++)
        {
            int j = (i + 1) % count;
            if (!first[i].Equals(first[j]))
            {
                indices.Add(a + i);
                indices.Add(a + j);
                indices.Add(b + j);
            }
            if (!second[i].Equals(second[j]))
            {
                indices.Add(a + i);
                indices.Add(b + j);
                indices.Add(b + i);
            }
        }
    }
}
