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
        double tip = section.InnerFlangeTipHeight;
        double root = section.RootRadius;
        double rootX = section.WebThickness + root;
        double rootY = section.InnerWebTangentHeight;
        var contour = new List<Vector2d> { new(0, h), new(0, -h), new(b, -h), new(b, -tip) };
        if (section.FlangeSlope == 0)
        {
            SectionOutline.AddQuarterArc(contour, rootX, -rootY, root, 0, -1, -1);
            SectionOutline.AddQuarterArc(contour, rootX, rootY, root, -1, 0, -1);
        }
        else
        {
            const int steps = 18;
            double sweep = section.RootFilletSweepRadians;
            for (int step = steps; step >= 0; step--)
                AddRootPoint(step, -1);
            for (int step = 0; step <= steps; step++)
                AddRootPoint(step, 1);

            void AddRootPoint(int step, int side)
            {
                var (sin, cos) = Math.SinCos(sweep * step / steps);
                contour.Add(new(rootX - root * cos, side * (rootY + root * sin)));
            }
        }
        contour.AddRange([new(b, tip), new(b, h)]);

        Vector3d[] front = contour.Select(point => frame.At(frame.End, point)).ToArray();
        Vector3d[] back = contour.Select(point => frame.At(frame.Start, point)).ToArray();
        return ExtrusionMesh.Create(id, front, back, frame.Axis);
    }

    private static Vector3d Vector(ModelVector3D value) => new(value.X, value.Y, value.Z);
}
