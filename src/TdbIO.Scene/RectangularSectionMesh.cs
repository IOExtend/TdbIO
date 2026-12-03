using IOScene;

namespace TdbIO.Scene;

internal static class RectangularSectionMesh
{
    internal static SceneGeometry? Create(int id, ModelPart part)
    {
        if (part.ResolveRectangularMemberGeometry() is not { } member)
            return null;

        const double metres = SectionExtrusionFrame.MetresPerMillimetre;
        var frame = new SectionExtrusionFrame(Vector(member.StartCenter) * metres, Vector(member.EndCenter) * metres,
            Vector(member.Axis), Vector(member.WidthAxis), Vector(member.HeightAxis));
        double h = member.Section.Height / 2;
        double w = member.Section.Width / 2;
        Vector2d[] contour = [new(-w, -h), new(w, -h), new(w, h), new(-w, h)];
        Vector3d[] front = contour.Select(point => frame.At(frame.End, point)).ToArray();
        Vector3d[] back = contour.Select(point => frame.At(frame.Start, point)).ToArray();
        return ExtrusionMesh.Create(id, front, back, frame.Axis);
    }

    private static Vector3d Vector(ModelVector3D point) => new(point.X, point.Y, point.Z);
}
