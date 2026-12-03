using IOScene;

namespace TdbIO.Scene;

internal static class TaperedISectionMesh
{
    internal static SceneGeometry? Create(int id, ModelPart part, ModelPoint start, ModelPoint end)
    {
        if (part.TaperedISection is not { } section ||
            SectionExtrusionFrame.Create(part, start, end) is not { } frame)
            return null;

        double slope = (section.EndHeight - section.StartHeight) * SectionExtrusionFrame.MetresPerMillimetre /
            (frame.End - frame.Start).Length;
        double upperDepth = section.FlangeThickness * double.Hypot(1, slope);
        if (!(Math.Min(section.StartHeight, section.EndHeight) > section.FlangeThickness + upperDepth))
            return null;

        Vector3d[] near = SectionAt(frame.Start, section.StartHeight);
        Vector3d[] far = SectionAt(frame.End, section.EndHeight);
        if (!SectionEndFittings.TryFitTaperedRings(part, frame, near, far, out var nearNormal, out var farNormal) ||
            PlateBoundaryTriangulation.Triangulate(near, nearNormal, out int nearWinding) is not { } nearTriangles ||
            PlateBoundaryTriangulation.Triangulate(far, farNormal, out int farWinding) is not { } farTriangles ||
            nearWinding != 1 || farWinding != 1)
            return null;

        return ExtrusionMesh.Assemble(id, far, near, frame.Axis, [near.Length], farTriangles, nearTriangles,
            farNormal, -nearNormal);

        Vector3d[] SectionAt(Vector3d origin, double height)
        {
            double b = section.FlangeWidth / 2, w = section.WebThickness / 2;
            double lower = section.FlangeThickness, upper = height - upperDepth;
            return
            [
                At(0, -b), At(lower, -b), At(lower, -w), At(upper, -w), At(upper, -b),
                At(height, -b), At(height, b), At(upper, b), At(upper, w), At(lower, w),
                At(lower, b), At(0, b),
            ];

            Vector3d At(double y, double z) => frame.At(origin, new(z, -(y + section.LowerFlangeOffset)));
        }
    }
}
