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

    private sealed class LegacyZKitTriangleSource
    {
        private readonly ILookup<uint, (LegacyReferenceInstance Instance, uint DrawableId)> _instances;
        private readonly Dictionary<uint, LegacyReferenceDrawableLink> _links;
        private readonly Dictionary<uint, LegacyReferenceZKitMesh> _meshes;

        public LegacyZKitTriangleSource(IReadOnlyList<LegacyReferenceInstance> instances,
            IReadOnlyList<LegacyReferenceDrawableLink> links, IReadOnlyList<LegacyReferenceZKitMesh> meshes)
        {
            _instances = instances.Select((instance, index) => (Instance: instance, DrawableId: (uint)index + 1))
                .ToLookup(item => item.Instance.DefinitionId);
            _links = links.ToDictionary(link => link.Id);
            _meshes = meshes.ToDictionary(mesh => mesh.Id);
        }

        public List<int>? Recover(uint definitionId, Vector3d[] vertices, List<int> original)
        {
            double originalArea = 0;
            for (int index = 0; index < original.Count; index += 3)
                originalArea += TriangleArea(vertices, original[index], original[index + 1], original[index + 2]);
            if (!double.IsFinite(originalArea)) return null;

            List<int>? recovery = null;
            foreach (var (instance, drawableId) in _instances[definitionId])
            {
                if (!_links.TryGetValue(drawableId, out var link) || link.ObjectId != instance.ObjectId ||
                    link.LayerId != instance.LayerId || link.MaterialId != instance.MaterialId ||
                    !_meshes.TryGetValue(drawableId, out var saved) || !MatchesVertices(instance, vertices, saved))
                    return null;

                var indices = saved.TriangleCornerIndices;
                var candidate = new List<int>(indices.Count);
                double area = 0;
                for (int index = 0; index < indices.Count; index += 3)
                {
                    int a = saved.Corners[indices[index]].VertexIndex;
                    int b = saved.Corners[indices[index + 1]].VertexIndex;
                    int c = saved.Corners[indices[index + 2]].VertexIndex;
                    double triangleArea = TriangleArea(vertices, a, b, c);
                    if (triangleArea == 0) continue;
                    area += triangleArea;
                    candidate.Add(a);
                    candidate.Add(b);
                    candidate.Add(c);
                }

                // Replacing a partial mesh must add surface area. Degenerate saved faces do not count.
                if (!double.IsFinite(area) || area <= originalArea * (1 + 1e-12) ||
                    (recovery != null && !recovery.SequenceEqual(candidate)))
                    return null;
                recovery ??= candidate;
            }
            return recovery;
        }

        private static bool MatchesVertices(LegacyReferenceInstance instance, Vector3d[] vertices, LegacyReferenceZKitMesh saved)
        {
            if (saved.Vertices.Count != vertices.Length) return false;
            var transform = new Transform3d(ToSceneVector(instance.AxisX), ToSceneVector(instance.AxisY),
                ToSceneVector(instance.AxisZ), ToSceneVector(instance.Origin));
            var origin = ToSceneVector(saved.Origin);
            for (int index = 0; index < vertices.Length; index++)
            {
                var placed = transform.Apply(vertices[index]) - origin;
                var actual = saved.Vertices[index];
                if (!Matches(placed.X, actual.X) || !Matches(placed.Y, actual.Y) || !Matches(placed.Z, actual.Z))
                    return false;
            }
            return true;

            // ZKit stores float offsets after placement. Allow single-precision rounding and 10 nm near zero.
            static bool Matches(double expected, double stored) =>
                Math.Abs(expected - stored) <= 1e-8 + Math.Abs(stored) * Math.ScaleB(1d, -22);
        }

        private static double TriangleArea(Vector3d[] vertices, int a, int b, int c)
        {
            var cross = Vector3d.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            return Math.Sqrt(Vector3d.Dot(cross, cross)) / 2;
        }
    }
}
