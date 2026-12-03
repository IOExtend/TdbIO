using IOScene;

namespace TdbIO.Scene;

internal static class RectangularSectionMesh
{
    internal static SceneGeometry? Create(int id, ModelPart part)
    {
        const double metres = SectionExtrusionFrame.MetresPerMillimetre;
        if (part.ResolveFittedRectangularMemberGeometry() is { } fitted)
        {
            var top = fitted.EndContour.Select(point => Vector(point) * metres).ToArray();
            var bottom = fitted.StartContour.Select(point => Vector(point) * metres).ToArray();
            return ExtrusionMesh.Assemble(id, top, bottom, Vector(fitted.Axis), [4], null,
                upperNormal: Vector(fitted.EndNormal), lowerNormal: Vector(fitted.StartNormal));
        }

        if (part.ResolveRectangularMemberGeometry() is not { } member)
            return null;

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
