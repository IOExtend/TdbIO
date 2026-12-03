using IOScene;

namespace TdbIO.Scene;

internal static class TaperedISectionMesh
{
    internal static SceneGeometry? Create(int id, ModelPart part)
    {
        if (part.ResolveTaperedISectionGeometry() is not { } member)
            return null;

        var axis = new Vector3d(member.Axis.X, member.Axis.Y, member.Axis.Z);
        double length = (ToMetres(member.EndReference) - ToMetres(member.StartReference)).Length;
        var near = member.StartContour.Select(ToMetres).ToArray();
        var far = member.EndContour.Select(ToMetres).ToArray();
        if (!SectionEndFittings.TryFitTaperedRings(part, axis, length, near, far, out var nearNormal, out var farNormal) ||
            PlateBoundaryTriangulation.Triangulate(near, nearNormal, out int nearWinding) is not { } nearTriangles ||
            PlateBoundaryTriangulation.Triangulate(far, farNormal, out int farWinding) is not { } farTriangles ||
            nearWinding != 1 || farWinding != 1)
            return null;

        return ExtrusionMesh.Assemble(id, far, near, axis, [near.Length], farTriangles, nearTriangles,
            farNormal, -nearNormal);
    }

    private static Vector3d ToMetres(ModelVector3D point) =>
        new Vector3d(point.X, point.Y, point.Z) * SectionExtrusionFrame.MetresPerMillimetre;
}
