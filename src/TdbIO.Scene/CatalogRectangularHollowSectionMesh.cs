using IOScene;

namespace TdbIO.Scene;

internal static class CatalogRectangularHollowSectionMesh
{
    private const int SegmentsPerCorner = 18;

    internal static SceneGeometry Create(int id, ModelRectangularHollowMemberGeometry member)
    {
        const double metres = SectionExtrusionFrame.MetresPerMillimetre;
        var frame = new SectionExtrusionFrame(Vector(member.StartCenter) * metres, Vector(member.EndCenter) * metres,
            Vector(member.Axis), Vector(member.WidthAxis), Vector(member.HeightAxis));
        var section = member.Section;

        const int count = 4 * (SegmentsPerCorner + 1);
        var outerStart = new Vector3d[count];
        var outerEnd = new Vector3d[count];
        var innerStart = new Vector3d[count];
        var innerEnd = new Vector3d[count];
        var outerNormals = new Vector3d[count];
        var innerNormals = new Vector3d[count];
        for (int corner = 0; corner < 4; corner++)
        {
            int widthSign = corner is 0 or 3 ? 1 : -1;
            int heightSign = corner < 2 ? 1 : -1;
            for (int sample = 0; sample <= SegmentsPerCorner; sample++)
            {
                int index = corner * (SegmentsPerCorner + 1) + sample;
                double angle = (corner + (double)sample / SegmentsPerCorner) * (Math.PI / 2);
                var (sin, cos) = Math.SinCos(angle);
                Vector2d outer = Point(0, section.OuterCornerRadius);
                Vector2d inner = Point(section.WallThickness, section.InnerCornerRadius);
                outerStart[index] = frame.At(frame.Start, outer);
                outerEnd[index] = frame.At(frame.End, outer);
                innerStart[index] = frame.At(frame.Start, inner);
                innerEnd[index] = frame.At(frame.End, inner);
                outerNormals[index] = frame.WidthAxis * cos + frame.HeightAxis * sin;
                innerNormals[index] = -outerNormals[index];

                Vector2d Point(double inset, double radius) => new(
                    widthSign * (section.Width / 2 - inset - radius) + cos * radius,
                    heightSign * (section.Height / 2 - inset - radius) + sin * radius);
            }
        }

        return HollowExtrusionMesh.Create(id, frame.Axis, outerStart, outerEnd, innerStart, innerEnd,
            outerNormals, innerNormals);
    }

    private static Vector3d Vector(ModelVector3D value) => new(value.X, value.Y, value.Z);
}
