using IOScene;

namespace TdbIO.Scene;

internal static class CatalogISectionMesh
{
    internal static SceneGeometry? Create(int id, ModelPart part, ModelPoint start, ModelPoint end, ProfileCatalogISection section)
    {
        if (SectionExtrusionFrame.Create(part, start, end, section.Height, section.Width) is not { } frame)
            return null;

        Vector2d[] contour = Outline(section);
        Vector3d[] front = contour.Select(point => frame.At(frame.End, point)).ToArray();
        Vector3d[] back = contour.Select(point => frame.At(frame.Start, point)).ToArray();
        return ExtrusionMesh.Create(id, front, back, frame.Axis);
    }

    private static Vector2d[] Outline(ProfileCatalogISection section)
    {
        double w = section.Width / 2;
        double h = section.Height / 2;
        double inner = h - section.FlangeThickness;
        double web = section.WebThickness / 2;
        double radius = section.RootRadius;
        double u = web + radius;
        double v = inner - radius;

        var points = new List<Vector2d> { new(-w, -h), new(w, -h), new(w, -inner) };
        SectionOutline.AddQuarterArc(points, u, -v, radius, 0, -1, -1);
        SectionOutline.AddQuarterArc(points, u, v, radius, -1, 0, -1);
        points.AddRange([new(w, inner), new(w, h), new(-w, h), new(-w, inner)]);
        SectionOutline.AddQuarterArc(points, -u, v, radius, 0, 1, -1);
        SectionOutline.AddQuarterArc(points, -u, -v, radius, 1, 0, -1);
        points.Add(new(-w, -inner));
        return points.ToArray();
    }
}
