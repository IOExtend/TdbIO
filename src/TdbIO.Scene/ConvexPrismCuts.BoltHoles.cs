using IOScene;

namespace TdbIO.Scene;

internal static partial class ConvexPrismCuts
{
    internal static SceneGeometry ApplyBoltHoles(SceneGeometry mesh, IEnumerable<ModelBoltRoundHoleRim> rims)
    {
        var original = mesh;
        foreach (var rim in rims)
        {
            var start = ToMetres(rim.Passage.First);
            var end = ToMetres(rim.Passage.Second);
            var axis = (end - start).Normalized();
            var x = ToMetres(rim.RadiusX);
            var y = ToMetres(rim.RadiusY);
            double alignment = Vector3d.Dot(Vector3d.Cross(x, y), axis);
            if (!double.IsFinite(alignment) || alignment == 0) continue;
            if (alignment < 0) y = -y;
            var first = new Vector3d[BoltHoleOutline.Segments];
            var last = new Vector3d[first.Length];
            for (int i = 0; i < first.Length; i++)
            {
                first[i] = BoltHoleOutline.At(start, x, y, i);
                last[i] = BoltHoleOutline.At(end, x, y, i);
            }
            if (SubtractRoundSweep(mesh, [first, last], -axis, axis, requireThrough: true) is { } cut)
                mesh = cut;
        }

        if (ReferenceEquals(mesh, original)) return mesh;
        // Face patches emit separate triangle vertices. Share vertices when their normals also match.
        var used = new Dictionary<(Vector3d Position, Vector3d Normal), int>();
        var positions = new List<Vector3d>();
        var normals = new List<Vector3d>();
        var indices = new int[mesh.Indices.Count];
        for (int i = 0; i < indices.Length; i++)
        {
            int oldIndex = mesh.Indices[i];
            var key = (Position: mesh.Vertices[oldIndex], Normal: mesh.Normals![oldIndex]);
            if (!used.TryGetValue(key, out int newIndex))
            {
                newIndex = positions.Count;
                used.Add(key, newIndex);
                positions.Add(key.Position);
                normals.Add(key.Normal);
            }
            indices[i] = newIndex;
        }
        mesh.Vertices = positions;
        mesh.Normals = normals;
        mesh.Indices = indices;
        return mesh;
    }
}
