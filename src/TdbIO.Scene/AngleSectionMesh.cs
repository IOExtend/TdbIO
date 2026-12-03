using IOScene;

namespace TdbIO.Scene;

internal static class AngleSectionMesh
{
    internal static SceneGeometry? Create(int id, ModelAngleMemberGeometry member, double rootRadius, double toeRadius)
    {
        const double metres = SectionExtrusionFrame.MetresPerMillimetre;
        var frame = new SectionExtrusionFrame(Vector(member.StartCorner) * metres, Vector(member.EndCorner) * metres,
            Vector(member.Axis), Vector(member.WidthAxis), Vector(member.HeightAxis));
        Vector2d[] outline = Outline(member.Section, rootRadius, toeRadius);
        Vector3d[] front = outline.Select(point => frame.At(frame.End, point)).ToArray();
        Vector3d[] back = outline.Select(point => frame.At(frame.Start, point)).ToArray();
        return ExtrusionMesh.Create(id, front, back, frame.Axis);
    }

    private static Vector3d Vector(ModelVector3D point) => new(point.X, point.Y, point.Z);

    private static Vector2d[] Outline(ModelAngleSection angle, double root, double toe)
    {
        var (height, width, thickness) = angle;
        var points = new List<Vector2d> { new(0, 0), new(0, -height) };
        SectionOutline.AddQuarterArc(points, thickness - toe, toe - height, toe, 0, -1, 1);
        SectionOutline.AddQuarterArc(points, thickness + root, -thickness - root, root, -1, 0, -1);
        SectionOutline.AddQuarterArc(points, width - toe, toe - thickness, toe, 0, -1, 1);
        SectionOutline.AddDistinct(points, new(width, 0));
        return points.ToArray();
    }
}
