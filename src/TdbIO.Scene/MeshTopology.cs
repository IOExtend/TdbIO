using IOScene;

namespace TdbIO.Scene;

internal static class MeshTopology
{
    internal static bool HasPairedEdges(IReadOnlyList<Vector3d> vertices, IReadOnlyList<int> indices)
    {
        var edges = new HashSet<(Vector3d Start, Vector3d End)>();
        for (int i = 0; i < indices.Count; i += 3)
        {
            Vector3d a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]];
            if (a == b || b == c || c == a || !edges.Add((a, b)) || !edges.Add((b, c)) || !edges.Add((c, a)))
                return false;
        }
        return edges.All(edge => edges.Contains((edge.End, edge.Start)));
    }
}
