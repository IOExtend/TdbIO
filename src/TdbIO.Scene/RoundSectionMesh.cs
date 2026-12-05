using IOScene;

namespace TdbIO.Scene;

internal static class RoundSectionMesh
{
    internal const int Segments = 72;
    private const double Metres = SectionExtrusionFrame.MetresPerMillimetre;

    internal static SceneGeometry? Create(int id, ModelRoundMemberGeometry member, ModelFittedRoundMemberGeometry? fitted)
    {
        double outer = member.Section.OuterDiameter * (Metres / 2);
        double inner = member.Section.InnerDiameter * (Metres / 2);
        if (!(outer > inner))
            return null;
        var frame = new SectionExtrusionFrame(Vector(member.StartCenter) * Metres, Vector(member.EndCenter) * Metres,
            Vector(member.Axis), Vector(member.WidthAxis), Vector(member.HeightAxis));

        var radial = Radial(frame);
        var (start, startRadial, startNormal) = Face(fitted?.Start, frame.Start, -frame.Axis);
        var (end, endRadial, endNormal) = Face(fitted?.End, frame.End, frame.Axis);
        var outerStart = Ring(startRadial, start, outer);
        var outerEnd = Ring(endRadial, end, outer);
        if (inner == 0)
            return fitted.HasValue
                ? ExtrusionMesh.Assemble(id, outerEnd, outerStart, frame.Axis, [Segments], null,
                    upperNormal: endNormal, lowerNormal: startNormal)
                : ExtrusionMesh.Create(id, outerEnd, outerStart, frame.Axis);

        var innerStart = Ring(startRadial, start, inner);
        var innerEnd = Ring(endRadial, end, inner);
        var inwardNormals = radial.Select(normal => -normal).ToArray();
        return HollowExtrusionMesh.Create(id, frame.Axis, outerStart, outerEnd, innerStart, innerEnd,
            radial, inwardNormals, startNormal, endNormal);

        (Vector3d Center, Vector3d[] Radial, Vector3d Normal) Face(
            ModelRoundEndGeometry? fittedEnd, Vector3d center, Vector3d normal)
        {
            if (fittedEnd is not { } face) return (center, radial, normal);
            var endFrame = frame with { WidthAxis = Vector(face.WidthDirection), HeightAxis = Vector(face.HeightDirection) };
            return (Vector(face.Center) * Metres, Radial(endFrame), Vector(face.Normal));
        }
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

    internal static SceneGeometry CreateExtension(int id, ModelRoundExtension extension)
    {
        var frame = new SectionExtrusionFrame(Vector(extension.StartCenter) * Metres, Vector(extension.ShoulderCenter) * Metres,
            Vector(extension.Axis), Vector(extension.WidthAxis), Vector(extension.HeightAxis));
        Vector3d end = Vector(extension.EndCenter) * Metres;
        double bodyRadius = extension.BodyRadius * Metres;
        double tipRadius = extension.TipRadius * Metres;
        var radial = Radial(frame);
        var bodyStart = Ring(radial, frame.Start, bodyRadius);
        var bodyEnd = Ring(radial, frame.End, bodyRadius);
        var tipStart = Ring(radial, frame.End, tipRadius);
        var tipEnd = Ring(radial, end, tipRadius);
        var vertices = new List<Vector3d>(10 * Segments);
        var normals = new List<Vector3d>(10 * Segments);
        var indices = new List<int>(24 * Segments);
        var forward = Enumerable.Repeat(frame.Axis, Segments).ToArray();
        var backward = Enumerable.Repeat(-frame.Axis, Segments).ToArray();
        AddBand(Enumerable.Repeat(frame.Start, Segments).ToArray(), bodyStart, backward);
        AddBand(bodyStart, bodyEnd, radial);
        AddBand(bodyEnd, tipStart, forward);
        AddBand(tipStart, tipEnd, radial);
        AddBand(tipEnd, Enumerable.Repeat(end, Segments).ToArray(), forward);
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

    private static Vector3d Vector(ModelVector3D v) => new(v.X, v.Y, v.Z);
}
