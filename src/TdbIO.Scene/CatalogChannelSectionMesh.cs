using IOScene;

namespace TdbIO.Scene;

internal static class CatalogChannelSectionMesh
{
    internal static SceneGeometry? Create(int id, ModelChannelMemberGeometry member)
    {
        const double metres = SectionExtrusionFrame.MetresPerMillimetre;
        var frame = new SectionExtrusionFrame(Vector(member.StartWebCenter) * metres, Vector(member.EndWebCenter) * metres,
            Vector(member.Axis), Vector(member.WidthAxis), Vector(member.HeightAxis));
        var section = member.Section;

        double h = section.Height / 2;
        double b = section.Width;
        double inner = h - section.FlangeThickness;
        double root = section.RootRadius;
        double rootX = section.WebThickness + root;
        var contour = new List<Vector2d> { new(0, h), new(0, -h), new(b, -h), new(b, -inner) };
        SectionOutline.AddQuarterArc(contour, rootX, root - inner, root, 0, -1, -1);
        SectionOutline.AddQuarterArc(contour, rootX, inner - root, root, -1, 0, -1);
        contour.AddRange([new(b, inner), new(b, h)]);

        Vector3d[] front = contour.Select(point => frame.At(frame.End, point)).ToArray();
        Vector3d[] back = contour.Select(point => frame.At(frame.Start, point)).ToArray();
        return ExtrusionMesh.Create(id, front, back, frame.Axis);
    }

    private static Vector3d Vector(ModelVector3D value) => new(value.X, value.Y, value.Z);
}
