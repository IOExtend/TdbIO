using IOScene;

namespace TdbIO.Scene;

internal static class CatalogAngleSectionMesh
{
    internal static SceneGeometry? Create(int id, ModelPart part, ModelPoint start, ModelPoint end, ProfileCatalogAngleSection section)
    {
        if (part.AngleSection != section.Section || part.AngleSectionPlacement is not { } placement ||
            SectionExtrusionFrame.Create(part, start, end)?.WithOffsets(
                placement.StartOffset, placement.EndOffset, placement.HeightOffset, placement.WidthOffset) is not { } frame)
            return null;

        Vector2d[] outline = Outline(section);
        Vector3d[] front = outline.Select(point => frame.At(frame.End, point)).ToArray();
        Vector3d[] back = outline.Select(point => frame.At(frame.Start, point)).ToArray();
        return ExtrusionMesh.Create(id, front, back, frame.Axis);
    }

    private static Vector2d[] Outline(ProfileCatalogAngleSection angle)
    {
        var (height, width, thickness) = angle.Section;
        double root = angle.RootRadius;
        double toe = angle.ToeRadius;
        var points = new List<Vector2d> { new(0, 0), new(0, -height) };
        SectionOutline.AddQuarterArc(points, thickness - toe, toe - height, toe, 0, -1, 1);
        SectionOutline.AddQuarterArc(points, thickness + root, -thickness - root, root, -1, 0, -1);
        SectionOutline.AddQuarterArc(points, width - toe, toe - thickness, toe, 0, -1, 1);
        SectionOutline.AddDistinct(points, new(width, 0));
        return points.ToArray();
    }
}
