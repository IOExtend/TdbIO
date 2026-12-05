using IOScene;

namespace TdbIO.Scene;

internal static class SectionEndFittings
{
    private const double DirectionTolerance = 1e-8;

    internal static void Apply(SceneGeometry geometry, ModelPart part)
    {
        if (!part.PlaneOperations.Any(operation => operation.IsFitting) ||
            geometry.Normals is not { } originalNormals)
            return;

        const double metres = SectionExtrusionFrame.MetresPerMillimetre;
        var positions = geometry.Vertices.Select(point =>
            new ModelVector3D(point.X / metres, point.Y / metres, point.Z / metres)).ToArray();
        if (part.ResolveStraightSectionFit(positions) is not { } fit) return;
        var axis = Vector(fit.Axis);
        var vertices = new Vector3d[positions.Length];
        var normals = new Vector3d[positions.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            var shift = fit.Displacements[i];
            vertices[i] = geometry.Vertices[i] + axis * (shift.Millimetres * metres);
            var capNormal = shift.IsStart ? fit.StartNormal : fit.EndNormal;
            Vector3d originalNormal = originalNormals[i];
            normals[i] = capNormal is { } normal && Math.Abs(Vector3d.Dot(originalNormal, axis)) >= 1 - DirectionTolerance
                ? Vector(normal) : originalNormal;
        }
        geometry.Vertices = vertices;
        geometry.Normals = normals;
    }

    private static Vector3d Vector(ModelVector3D value) => new(value.X, value.Y, value.Z);
}
