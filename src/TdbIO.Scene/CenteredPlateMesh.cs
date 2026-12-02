using IOScene;

namespace TdbIO.Scene;

internal static class CenteredPlateMesh
{
    public static bool TryCreate(int id, ModelPlateGeometry plate, IReadOnlyList<ModelPartGeometryOperation> operations,
        out SceneGeometry? mesh)
    {
        var normal = Scale(plate.Normal, 1);
        Vector3d[] top = SampleBoundary(plate.PositiveFace, plate.Arcs, normal, plate.Thickness / 2);
        Vector3d[] bottom = SampleBoundary(plate.NegativeFace, plate.Arcs, normal, -plate.Thickness / 2);
        if (plate.Arcs.Count == 0 && operations.Count != 0 &&
            PlanarPlateCuts.TryCreate(id, top, bottom, normal, operations, out mesh))
            return true;
        mesh = ExtrusionMesh.Create(id, top, bottom, normal);
        return mesh is not null;
    }

    internal static Vector3d[] SampleBoundary(IReadOnlyList<ModelVector3D> face, IReadOnlyList<ModelPlateArc> arcs,
        Vector3d normal, double depth)
    {
        const double metres = 0.001;
        if (arcs.Count == 0)
            return face.Select(point => Scale(point, metres)).ToArray();

        const double maxStep = Math.PI / 36;
        var boundary = new List<Vector3d>(face.Count);
        int arcIndex = 0;
        for (int i = 0; i < face.Count; i++)
        {
            Vector3d start = Scale(face[i], metres);
            boundary.Add(start);
            if (arcIndex == arcs.Count || arcs[arcIndex].StartVertexIndex != i) continue;

            ModelPlateArc arc = arcs[arcIndex++];
            Vector3d center = Scale(arc.Center, metres) + normal * (depth * metres);
            Vector3d radial = start - center;
            Vector3d tangent = Vector3d.Cross(normal, radial);
            int steps = (int)Math.Ceiling(Math.Abs(arc.SweepRadians) / maxStep);
            for (int step = 1; step < steps; step++)
            {
                var (sin, cos) = Math.SinCos(step * arc.SweepRadians / steps);
                boundary.Add(center + radial * cos + tangent * sin);
            }
        }
        return boundary.ToArray();
    }

    private static Vector3d Scale(ModelVector3D point, double factor) => new(point.X * factor, point.Y * factor, point.Z * factor);
}
