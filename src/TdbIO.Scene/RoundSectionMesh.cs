using IOScene;

namespace TdbIO.Scene;

internal static class RoundSectionMesh
{
    private const int Segments = 72;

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
        var vertices = new List<Vector3d>(8 * Segments);
        var normals = new List<Vector3d>(8 * Segments);
        var indices = new List<int>(24 * Segments);
        var inwardNormals = radial.Select(normal => -normal).ToArray();
        var positiveNormals = Enumerable.Repeat(frame.Axis, Segments).ToArray();
        var negativeNormals = Enumerable.Repeat(-frame.Axis, Segments).ToArray();
        AddBand(outerStart, outerEnd, radial);
        AddBand(innerEnd, innerStart, inwardNormals);
        AddBand(outerEnd, innerEnd, positiveNormals);
        AddBand(innerStart, outerStart, negativeNormals);

        return new SceneGeometry
        {
            Id = id,
            Topology = SceneTopology.Triangles,
            Vertices = vertices,
            Normals = normals,
            Indices = indices,
        };

        Vector3d[] Ring(Vector3d center, double radius) =>
            radial.Select(direction => center + direction * radius).ToArray();

        void AddBand(Vector3d[] first, Vector3d[] second, Vector3d[] ringNormals)
        {
            int a = vertices.Count;
            int b = a + Segments;
            vertices.AddRange(first);
            vertices.AddRange(second);
            normals.AddRange(ringNormals);
            normals.AddRange(ringNormals);

            for (int i = 0; i < Segments; i++)
            {
                int j = (i + 1) % Segments;
                indices.Add(a + i);
                indices.Add(a + j);
                indices.Add(b + j);
                indices.Add(a + i);
                indices.Add(b + j);
                indices.Add(b + i);
            }
        }
    }
}
