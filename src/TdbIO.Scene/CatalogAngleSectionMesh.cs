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
        var points = new List<Vector2d>();
        Add(0, 0);
        Add(height, 0);
        AddQuarter(height - toe, thickness - toe, toe, 1, 0, 1);
        AddQuarter(thickness + root, thickness + root, root, 0, -1, -1);
        AddQuarter(thickness - toe, width - toe, toe, 1, 0, 1);
        Add(0, width);
        return points.ToArray();

        void Add(double y, double z)
        {
            var point = new Vector2d(z, -y);
            if (points.Count == 0 || !points[^1].Equals(point))
                points.Add(point);
        }

        void AddQuarter(double y, double z, double radius, int dy, int dz, int direction)
        {
            Add(y + radius * dy, z + radius * dz);
            if (radius == 0)
                return;

            const int steps = 18;
            for (int step = 1; step < steps; step++)
            {
                var (sin, cos) = Math.SinCos(direction * step * (Math.PI / 2) / steps);
                Add(y + radius * (dy * cos - dz * sin), z + radius * (dz * cos + dy * sin));
            }
            Add(y - radius * dz * direction, z + radius * dy * direction);
        }
    }
}
