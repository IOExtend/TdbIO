using IOScene;

namespace TdbIO.Scene;

internal static partial class ConvexPrismCuts
{
    internal static SceneGeometry? ApplyISectionTools(SceneGeometry mesh,
        IReadOnlyList<ModelPartGeometryOperation> operations, ProfileCatalogDocument? catalog)
    {
        if (catalog is null) return mesh;
        foreach (var operation in operations)
        {
            if (operation.ResolveISectionCutGeometry(catalog) is not { } tool) continue;
            var prisms = ISectionPrisms(tool).Where(planes =>
                !planes.Any(plane => mesh.Vertices.All(point => plane.Distance(point) >= 0))).ToArray();
            if (prisms.Length == 0) continue;
            if (!TrySubtract(mesh, prisms, bounded: true, out var result) &&
                !ParallelPrismCuts.TryApplyISection(mesh, tool, out result))
                continue;
            if (result is null) return null;
            mesh = result;
        }
        return mesh;
    }

    private static IEnumerable<CutPlane[]> ISectionPrisms(ModelISectionMemberGeometry tool)
    {
        var frame = new SectionExtrusionFrame(ToMetres(tool.StartCenter), ToMetres(tool.EndCenter),
            Direction(tool.Axis), Direction(tool.WidthAxis), Direction(tool.HeightAxis));
        var start = CatalogISectionMesh.Outline(tool.Section).Select(point => frame.At(frame.Start, point)).ToArray();
        if (PlateBoundaryTriangulation.Triangulate(start, frame.Axis, out int winding) is not { } indices)
            yield break;
        if (winding < 0) Array.Reverse(start);

        // Subtract the whole partition together so walls shared by the prisms are omitted.
        var near = new CutPlane(frame.Start, -frame.Axis);
        var far = new CutPlane(frame.End, frame.Axis);
        for (int i = 0; i < indices.Length; i += 3)
        {
            var a = start[indices[i]];
            var b = start[indices[i + 1]];
            var c = start[indices[i + 2]];
            yield return [Side(a, b), Side(b, c), Side(c, a), near, far];
        }

        CutPlane Side(Vector3d a, Vector3d b) => new(a, Vector3d.Cross(b - a, frame.Axis).Normalized());
        static Vector3d Direction(ModelVector3D v) => new(v.X, v.Y, v.Z);
    }
}
