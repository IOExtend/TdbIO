namespace TdbIO.Internal;

internal static partial class BoltReferenceFrameReader
{
    private static ModelBoltFrame? ResolveFromBoundaryPlanes(ModelBolt bolt, ModelVector3D origin, ModelVector3D x,
        PositioningRow position, out List<PassagePart>? parts)
    {
        parts = null;
        if (bolt.Penetrations is not [var first, var second] ||
            ReadPassageReference(first, catalog: null) is not { } a ||
            ReadPassageReference(second, catalog: null) is not { } b ||
            !(a.Geometry.Plate is not null && b.Geometry.Member is not null ||
              a.Geometry.Member is not null && b.Geometry.Plate is not null))
            return null;

        var auxiliary = Math.Abs(x.Z) < 0.9 ? new ModelVector3D(0, 0, 1) : new ModelVector3D(0, 1, 0);
        if (x.Cross(auxiliary).Unit() is not { } u) return null;
        var v = x.Cross(u);
        ModelBoltFrame? resolved = null;
        foreach (var reference in new[] { a, b })
        foreach (var point in new[] { reference.FirstPoint, reference.SecondPoint })
        foreach (var plane in BoundaryPlanes(reference.Geometry))
        foreach (var z in BoundaryAxes(point, plane, origin, x, u, v, position))
        {
            if (resolved is { } previous && Close(previous.AxisZ, z)) continue;
            var candidate = CreateFrame(origin, x, z.Cross(x), z, position);
            if (!a.Matches(candidate) || !b.Matches(candidate)) continue;
            if (resolved.HasValue) return null;
            resolved = candidate;
        }

        if (resolved.HasValue)
            parts = [a.Geometry, b.Geometry];
        return resolved;
    }

    private static IEnumerable<(ModelVector3D Origin, ModelVector3D Normal)> BoundaryPlanes(PassagePart part)
    {
        if (part.Plate is { } plate)
        {
            yield return (plate.NegativeFace[0], plate.Normal);
            yield return (plate.PositiveFace[0], plate.Normal);
        }
        else if (part.Member is { } member)
        {
            foreach (var face in member.Faces)
            {
                yield return (Translate(member.Origin, face.Normal, face.Minimum), face.Normal);
                yield return (Translate(member.Origin, face.Normal, face.Maximum), face.Normal);
            }
        }
    }

    private static IEnumerable<ModelVector3D> BoundaryAxes(ModelVector3D point,
        (ModelVector3D Origin, ModelVector3D Normal) plane, ModelVector3D origin,
        ModelVector3D x, ModelVector3D u, ModelVector3D v, PositioningRow position)
    {
        double y = (double)position.PlaneOffset + point.Y;
        double z = (double)position.DepthOffset + point.Z;
        var normal = plane.Normal;
        // Substituting Z = u cos(t) + v sin(t) and Y = Z × X in the plane equation gives a cos(t) + b sin(t) = c.
        double a = u.Cross(x).Dot(normal) * y + u.Dot(normal) * z;
        double b = v.Cross(x).Dot(normal) * y + v.Dot(normal) * z;
        double c = RelativeTo(plane.Origin, Translate(origin, x, (double)position.Field4 + point.X)).Dot(normal);
        double magnitude = double.Hypot(a, b);
        if (!(magnitude > FaceTolerance && Math.Abs(c) <= magnitude))
            yield break;

        a /= magnitude;
        b /= magnitude;
        double parallel = c / magnitude;
        double perpendicular = Math.Sqrt(1 - parallel * parallel);
        yield return Translate(Scale(u, a * parallel - b * perpendicular), v, b * parallel + a * perpendicular);
        if (perpendicular > 0)
            yield return Translate(Scale(u, a * parallel + b * perpendicular), v, b * parallel - a * perpendicular);
    }

    private static ModelVector3D Translate(ModelVector3D point, ModelVector3D direction, double distance) =>
        new(point.X + direction.X * distance, point.Y + direction.Y * distance, point.Z + direction.Z * distance);
}
