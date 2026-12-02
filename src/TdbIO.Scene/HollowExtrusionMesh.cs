using IOScene;

namespace TdbIO.Scene;

internal static class HollowExtrusionMesh
{
    internal static SceneGeometry Create(int id, Vector3d axis,
        Vector3d[] outerStart, Vector3d[] outerEnd, Vector3d[] innerStart, Vector3d[] innerEnd,
        Vector3d[] outerNormals, Vector3d[] innerNormals)
    {
        int count = outerStart.Length;
        var vertices = new List<Vector3d>(8 * count);
        var normals = new List<Vector3d>(8 * count);
        var indices = new List<int>(24 * count);
        AddBand(outerStart, outerEnd, outerNormals);
        AddBand(innerEnd, innerStart, innerNormals);
        AddBand(outerEnd, innerEnd, Enumerable.Repeat(axis, count).ToArray());
        AddBand(innerStart, outerStart, Enumerable.Repeat(-axis, count).ToArray());

        return new SceneGeometry
        {
            Id = id,
            Topology = SceneTopology.Triangles,
            Vertices = vertices,
            Normals = normals,
            Indices = indices,
        };

        void AddBand(Vector3d[] first, Vector3d[] second, Vector3d[] ringNormals)
        {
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
}
