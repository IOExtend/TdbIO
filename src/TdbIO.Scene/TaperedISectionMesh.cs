using IOScene;

namespace TdbIO.Scene;

internal static class TaperedISectionMesh
{
    internal static SceneGeometry? Create(int id, ModelPart part)
    {
        if (part.ResolveFittedTaperedISectionGeometry() is not { } member)
            return null;

        var axis = Vector(member.Axis);
        var nearNormal = Vector(member.StartNormal);
        var farNormal = Vector(member.EndNormal);
        var near = member.StartContour.Select(ToMetres).ToArray();
        var far = member.EndContour.Select(ToMetres).ToArray();
        if (PlateBoundaryTriangulation.Triangulate(near, -nearNormal, out int nearWinding) is not { } nearTriangles ||
            PlateBoundaryTriangulation.Triangulate(far, farNormal, out int farWinding) is not { } farTriangles ||
            nearWinding != 1 || farWinding != 1)
            return null;

        return ExtrusionMesh.Assemble(id, far, near, axis, [near.Length], farTriangles, nearTriangles,
            farNormal, nearNormal);
    }

    private static Vector3d ToMetres(ModelVector3D point) =>
        Vector(point) * SectionExtrusionFrame.MetresPerMillimetre;

    private static Vector3d Vector(ModelVector3D value) => new(value.X, value.Y, value.Z);
}
