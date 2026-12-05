using IOScene;

namespace TdbIO.Scene;

internal static class AngleSectionMesh
{
    internal static SceneGeometry? Create(int id, ModelAngleProfileGeometry profile)
    {
        const double metres = SectionExtrusionFrame.MetresPerMillimetre;
        var member = profile.Member;
        var frame = new SectionExtrusionFrame(Vector(member.StartCorner) * metres, Vector(member.EndCorner) * metres,
            Vector(member.Axis), Vector(member.WidthAxis), Vector(member.HeightAxis));
        var section = member.Section;
        var outline = new List<Vector2d> { new(0, 0), new(0, -section.Height) };
        AddArc(outline, profile.HeightToe);
        AddArc(outline, profile.Root);
        AddArc(outline, profile.WidthToe);
        SectionOutline.AddDistinct(outline, new(section.Width, 0));
        Vector3d[] front = outline.Select(point => frame.At(frame.End, point)).ToArray();
        Vector3d[] back = outline.Select(point => frame.At(frame.Start, point)).ToArray();
        return ExtrusionMesh.Create(id, front, back, frame.Axis);
    }

    private static Vector3d Vector(ModelVector3D point) => new(point.X, point.Y, point.Z);

    private static void AddArc(List<Vector2d> points, ModelAngleBoundaryArc arc) =>
        SectionOutline.AddQuarterArc(points, arc.CenterWidth, -arc.CenterHeight, arc.Radius,
            arc.StartWidthDirection, -arc.StartHeightDirection, -arc.QuarterTurn);
}
