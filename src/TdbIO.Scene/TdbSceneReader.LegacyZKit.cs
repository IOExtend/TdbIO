using IOScene;

namespace TdbIO.Scene;

public static partial class TdbSceneReader
{
    private static LegacyReferenceInstance AsPlacedInstance(LegacyReferenceDrawableLink link) =>
        new(link.Id, link.MaterialId, link.LayerId, link.ObjectId, default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));

    private static IReadOnlyList<LegacyReferenceCurveSet> ReadZKitCurves(LegacyReferenceZKitDocument zkit) =>
        zkit.CurveSets.Concat(zkit.Meshes.Where(mesh => mesh.TriangleCornerIndices.Count == 0)
            .Select(mesh => new LegacyReferenceCurveSet(mesh.Id, mesh.ReadLineSegments().ToArray(), []))).ToArray();

    private static (int? Mesh, int? Lines, int? Points) AddZKitMesh(SceneDocument scene, LegacyReferenceZKitMesh mesh)
    {
        var origin = ToSceneVector(mesh.Origin);
        int id = scene.Geometries.Count + 1;
        scene.Geometries.Add(new SceneGeometry
        {
            Id = id,
            Topology = SceneTopology.Triangles,
            Vertices = mesh.Corners.Select(corner => origin + ToSceneVector(mesh.Vertices[corner.VertexIndex])).ToArray(),
            Normals = mesh.Corners.Select(corner => ToSceneVector(mesh.Normals[corner.NormalIndex])).ToArray(),
            Indices = mesh.TriangleCornerIndices.Select(index => (int)index).ToArray(),
        });
        var (lines, points) = TrimBimSceneReader.AddCurveGeometry(scene, mesh.ReadLineSegments(), [], metresPerUnit: 1);
        return (id, lines, points);
    }

    private static double LegacyMeshSurfaceArea(Vector3d[] vertices, IReadOnlyList<int> indices)
    {
        double area = 0;
        for (int index = 0; index < indices.Count; index += 3)
        {
            var a = vertices[indices[index]];
            var b = vertices[indices[index + 1]];
            var c = vertices[indices[index + 2]];
            var cross = Vector3d.Cross(b - a, c - a);
            area += Math.Sqrt(Vector3d.Dot(cross, cross)) / 2;
        }
        return area;
    }
}
