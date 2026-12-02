using IOScene;

namespace TdbIO.Scene;

internal static class RoundSectionMesh
{
    internal const int Segments = 72;

    internal static SceneGeometry? Create(int id, ModelPart part, ModelPoint start, ModelPoint end, ModelRoundSection section)
    {
        double outer = section.OuterDiameter * (SectionExtrusionFrame.MetresPerMillimetre / 2);
        double inner = section.InnerDiameter * (SectionExtrusionFrame.MetresPerMillimetre / 2);
        if (!double.IsFinite(outer) || !(outer > inner && inner >= 0) ||
            part.ISectionPlacement is not { HeightFactor: 0, WidthFactor: 0 } ||
            SectionExtrusionFrame.Create(part, start, end, section.OuterDiameter, section.OuterDiameter) is not { } frame)
            return null;

        var radial = new Vector3d[Segments];
        for (int i = 0; i < radial.Length; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.Tau / Segments);
            radial[i] = frame.WidthAxis * cos + frame.HeightAxis * sin;
        }

        var outerStart = Ring(frame.Start, outer);
        var outerEnd = Ring(frame.End, outer);
        if (inner == 0)
            return ExtrusionMesh.Create(id, outerEnd, outerStart, frame.Axis);

        var innerStart = Ring(frame.Start, inner);
        var innerEnd = Ring(frame.End, inner);
        var inwardNormals = radial.Select(normal => -normal).ToArray();
        return HollowExtrusionMesh.Create(id, frame.Axis, outerStart, outerEnd, innerStart, innerEnd,
            radial, inwardNormals);

        Vector3d[] Ring(Vector3d center, double radius) =>
            radial.Select(direction => center + direction * radius).ToArray();
    }
}
