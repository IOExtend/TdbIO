using IOScene;

namespace TdbIO.Scene;

internal static class RoundSectionMesh
{
    internal const int Segments = 72;
    private const double Metres = SectionExtrusionFrame.MetresPerMillimetre;

    internal static Dictionary<int, Extension> FindExtensions(TeklaModel model)
    {
        var owners = model.Parts.SelectMany(part => part.GeometryOperations)
            .Where(operation => operation.Relation.Type == 38).ToLookup(operation => operation.Operand.Id);
        var result = new Dictionary<int, Extension>();
        foreach (var part in model.Parts)
        {
            if (part.GeometryOperations is [var operation] && operation.Relation.Type == 38 &&
                owners[operation.Operand.Id].Count() == 1 && ReadExtension(part, operation.Operand) is { } extension)
                result.Add(part.Id, extension);
        }
        return result;
    }

    private static Extension? ReadExtension(ModelPart part, ModelPart operand)
    {
        const double jointToleranceMetres = 1e-9;
        if (part is not { IsCuttingOperand: false, PlaneOperations.Count: 0, StartPoint: { } start, EndPoint: { } end,
                RoundSection: { InnerDiameter: 0 } section, ISectionPlacement: { HeightFactor: 0, WidthFactor: 0 } } ||
            operand is not { Type: 38, Subtype: 0, IsCuttingOperand: false, PlaneOperations.Count: 0,
                GeometryOperations.Count: 0, StartPoint: { } operandStart, EndPoint: { } operandEnd,
                LocalFrame: { } local, RoundSection: { InnerDiameter: 0 } tip,
                ISectionPlacement: { HeightFactor: 0, WidthFactor: 0 } } ||
            !(tip.OuterDiameter > 0 && section.OuterDiameter > tip.OuterDiameter && double.IsFinite(section.OuterDiameter)) ||
            SectionExtrusionFrame.Create(part, start, end) is not { } frame ||
            SectionExtrusionFrame.Create(local, operandStart, operandEnd) is not { } added)
            return null;

        var origin = new Vector3d(local.Origin.X * Metres, local.Origin.Y * Metres, local.Origin.Z * Metres);
        Vector3d delta = added.End - frame.End;
        double length = Vector3d.Dot(delta, frame.Axis);
        Vector3d axial = frame.Axis * length;
        if (!((added.Start - origin).Length <= jointToleranceMetres &&
              (added.Start - frame.End).Length <= jointToleranceMetres &&
              (delta - axial).Length <= jointToleranceMetres && length > 0))
            return null;

        return new(operand.Id, frame, frame.End + axial,
            section.OuterDiameter * (Metres / 2), tip.OuterDiameter * (Metres / 2));
    }

    internal static SceneGeometry? Create(int id, ModelPart part, ModelPoint start, ModelPoint end, ModelRoundSection section)
    {
        double outer = section.OuterDiameter * (Metres / 2);
        double inner = section.InnerDiameter * (Metres / 2);
        if (!double.IsFinite(outer) || !(outer > inner && inner >= 0))
            return null;

        SectionExtrusionFrame? extrusion = null;
        if (inner == 0 && part.RoundSectionDepthOffset is double depth)
            extrusion = SectionExtrusionFrame.Create(part, start, end)?.WithOffsets(0, 0, 0, depth);
        else if (part.ISectionPlacement is { HeightFactor: 0, WidthFactor: 0 })
            extrusion = SectionExtrusionFrame.Create(part, start, end, section.OuterDiameter, section.OuterDiameter);
        if (extrusion is not { } frame)
            return null;

        var radial = Radial(frame);
        var outerStart = Ring(radial, frame.Start, outer);
        var outerEnd = Ring(radial, frame.End, outer);
        if (inner == 0)
            return ExtrusionMesh.Create(id, outerEnd, outerStart, frame.Axis);

        var innerStart = Ring(radial, frame.Start, inner);
        var innerEnd = Ring(radial, frame.End, inner);
        var inwardNormals = radial.Select(normal => -normal).ToArray();
        return HollowExtrusionMesh.Create(id, frame.Axis, outerStart, outerEnd, innerStart, innerEnd,
            radial, inwardNormals);
    }

    internal static SceneGeometry? CreateStraightBar(int id, ModelVector3D start, ModelVector3D end, double diameter)
    {
        var first = new Vector3d(start.X * Metres, start.Y * Metres, start.Z * Metres);
        var last = new Vector3d(end.X * Metres, end.Y * Metres, end.Z * Metres);
        Vector3d direction = last - first;
        double length = direction.Length;
        double radius = diameter * (Metres / 2);
        if (!(length > 0 && radius > 0 && double.IsFinite(length) && double.IsFinite(radius))) return null;

        Vector3d axis = direction.Normalized();
        var across = Math.Abs(axis.Z) < 0.9 ? new Vector3d(0, 0, 1) : new Vector3d(0, 1, 0);
        Vector3d width = Vector3d.Cross(axis, across).Normalized();
        Vector3d height = Vector3d.Cross(axis, width);
        var frame = new SectionExtrusionFrame(first, last, axis, width, height);
        Vector3d[] radial = Radial(frame);
        return ExtrusionMesh.Create(id, Ring(radial, last, radius), Ring(radial, first, radius), axis);
    }

    private static Vector3d[] Radial(SectionExtrusionFrame frame)
    {
        var radial = new Vector3d[Segments];
        for (int i = 0; i < radial.Length; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.Tau / Segments);
            radial[i] = frame.WidthAxis * cos + frame.HeightAxis * sin;
        }
        return radial;
    }

    private static Vector3d[] Ring(Vector3d[] radial, Vector3d center, double radius) =>
        radial.Select(direction => center + direction * radius).ToArray();

    internal readonly record struct Extension(int OperandId, SectionExtrusionFrame Frame, Vector3d End,
        double BodyRadius, double TipRadius)
    {
        internal SceneGeometry Create(int id)
        {
            var radial = Radial(Frame);
            var bodyStart = Ring(radial, Frame.Start, BodyRadius);
            var bodyEnd = Ring(radial, Frame.End, BodyRadius);
            var tipStart = Ring(radial, Frame.End, TipRadius);
            var tipEnd = Ring(radial, End, TipRadius);
            var vertices = new List<Vector3d>(10 * Segments);
            var normals = new List<Vector3d>(10 * Segments);
            var indices = new List<int>(24 * Segments);
            var forward = Enumerable.Repeat(Frame.Axis, Segments).ToArray();
            var backward = Enumerable.Repeat(-Frame.Axis, Segments).ToArray();
            AddBand(Enumerable.Repeat(Frame.Start, Segments).ToArray(), bodyStart, backward);
            AddBand(bodyStart, bodyEnd, radial);
            AddBand(bodyEnd, tipStart, forward);
            AddBand(tipStart, tipEnd, radial);
            AddBand(tipEnd, Enumerable.Repeat(End, Segments).ToArray(), forward);
            return new SceneGeometry
            {
                Id = id,
                Topology = SceneTopology.Triangles,
                Vertices = vertices,
                Normals = normals,
                Indices = indices,
            };

            void AddBand(Vector3d[] first, Vector3d[] second, Vector3d[] ringNormals) =>
                HollowExtrusionMesh.AppendBand(vertices, normals, indices, first, second, ringNormals);
        }
    }
}
