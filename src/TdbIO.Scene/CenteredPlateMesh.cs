using IOScene;

namespace TdbIO.Scene;

internal static class CenteredPlateMesh
{
    public static bool TryCreate(int id, ModelPlateGeometry plate, IReadOnlyList<ModelPartGeometryOperation> operations,
        ProfileCatalogDocument? catalog, out SceneGeometry? mesh)
    {
        mesh = null;
        var normal = Scale(plate.Normal, 1);
        Vector3d[] top = SampleBoundary(plate.PositiveFace, plate.Arcs, normal, plate.Thickness / 2);
        Vector3d[] bottom = SampleBoundary(plate.NegativeFace, plate.Arcs, normal, -plate.Thickness / 2);
        bool throughCutsApplied = plate.Arcs.Count == 0 && operations.Count != 0 &&
            PlanarPlateCuts.TryCreate(id, plate, top, bottom, normal, operations, catalog, out mesh);
        if (!throughCutsApplied)
            mesh = ExtrusionMesh.Create(id, top, bottom, normal);
        if (mesh is not null && Math.Abs(normal.Z) >= 1 - 1e-10 &&
            operations.Any(op => op.IsPolygonalContourCut ||
                (op.Operand.CenteredPlateGeometry is null && op.ResolveContourCutGeometry(catalog) is not null)) &&
            ParallelPrismCuts.TryApply(mesh, operations, catalog, out var layered, throughCutsApplied))
        {
            mesh = layered;
            return true;
        }
        return throughCutsApplied || mesh is not null;
    }

    internal static Vector3d[] SampleBoundary(IReadOnlyList<ModelVector3D> face, IReadOnlyList<ModelPlateArc> arcs,
        Vector3d normal, double depth)
    {
        const double metres = 0.001;
        if (arcs.Count == 0)
            return face.Select(point => Scale(point, metres)).ToArray();

        const double angleLimit = Math.PI / 36;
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
            double maxStep = CircularArcSampling.MaxStep(arc.Radius * metres, angleLimit);
            int steps = (int)Math.Clamp(Math.Ceiling(Math.Abs(arc.SweepRadians) / maxStep), 1, 1024);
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
