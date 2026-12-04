namespace TdbIO.Internal;

internal static partial class BoltReferenceFrameReader
{
    private static ModelBoltFrame? ResolveFromBoundaryPlanes(ModelBolt bolt, ModelVector3D origin, ModelVector3D x,
        PositioningRow position, out List<PassagePart>? parts)
    {
        parts = null;
        if (ReadPlateAndRectangle(bolt) is not { } pair)
            return null;

        var (a, b) = pair;
        var candidates = FindBoundaryCandidates([a, b], origin, x, position);
        var resolved = candidates.Count switch
        {
            0 => null,
            1 => candidates[0],
            _ => ResolvePerpendicularSectionPassage((a.Geometry.Member ?? b.Geometry.Member)!, candidates, origin, x,
                position, frame => a.Matches(frame) && b.Matches(frame))
        };
        if (resolved.HasValue)
            parts = [a.Geometry, b.Geometry];
        return resolved;
    }

    private static ModelBoltFrame? ResolveFromUpdatedPlate(ModelBolt bolt, ModelVector3D origin, ModelVector3D x,
        PositioningRow position, out List<PassagePart>? parts)
    {
        parts = null;
        if (bolt.HoleCreationTimeIds is not { Earliest: > 0 } times || ReadPlateAndRectangle(bolt) is not { } pair)
            return null;

        var (a, b) = pair;
        var (plate, section) = a.Geometry.Plate is not null ? (a, b) : (b, a);
        if (plate.Geometry is not { Plate: { } geometry, AllowTiltedPlate: true } ||
            plate.Geometry.Part.LocalAxesCreationTimeId is not long plateTime || plateTime <= times.Latest ||
            section.Geometry.Part.LocalAxesCreationTimeId is not long sectionTime ||
            sectionTime <= 0 || sectionTime >= times.Earliest)
            return null;

        // The current plate axes were inserted after the saved hole boundaries.
        // The older rectangular section must determine the bolt direction on its own.
        var candidates = FindBoundaryCandidates([section], origin, x, position);
        if (candidates.Count == 0 ||
            ResolvePerpendicularSectionPassage(section.Geometry.Member!, candidates, origin, x,
                position, section.Matches) is not { } frame ||
            IntersectPlate(frame, plate.FirstPoint with { Z = 0 }, geometry, allowTilted: true) is null)
            return null;

        parts = [a.Geometry, b.Geometry];
        return frame;
    }

    private static (PassageReference First, PassageReference Second)? ReadPlateAndRectangle(ModelBolt bolt)
    {
        if (bolt.Penetrations is not [var first, var second] ||
            ReadPassageReference(first, catalog: null) is not { } a ||
            ReadPassageReference(second, catalog: null) is not { } b)
            return null;

        return a.Geometry.Plate is not null && b.Geometry.Member is not null ||
            a.Geometry.Member is not null && b.Geometry.Plate is not null ? (a, b) : null;
    }

    private static List<ModelBoltFrame> FindBoundaryCandidates(PassageReference[] references, ModelVector3D origin,
        ModelVector3D x, PositioningRow position)
    {
        var auxiliary = Math.Abs(x.Z) < 0.9 ? new ModelVector3D(0, 0, 1) : new ModelVector3D(0, 1, 0);
        if (x.Cross(auxiliary).Unit() is not { } u) return [];
        var v = x.Cross(u);
        var candidates = new List<ModelBoltFrame>();
        foreach (var reference in references)
        foreach (var point in new[] { reference.FirstPoint, reference.SecondPoint })
        foreach (var plane in BoundaryPlanes(reference.Geometry))
        foreach (var z in BoundaryAxes(point, plane, origin, x, u, v, position))
        {
            if (candidates.Any(previous => Close(previous.AxisZ, z))) continue;
            var candidate = CreateFrame(origin, x, z.Cross(x), z, position);
            if (!references.All(item => item.Matches(candidate))) continue;
            candidates.Add(candidate);
        }

        return candidates;
    }

    private static ModelBoltFrame? ResolvePerpendicularSectionPassage(RectangularBoltReference member,
        List<ModelBoltFrame> candidates, ModelVector3D origin, ModelVector3D x, PositioningRow position,
        Func<ModelBoltFrame, bool> matches)
    {
        double span = member.FirstPoint.Z - member.SecondPoint.Z;
        const double spanTolerance = 1e-8;
        var normals = member.Faces.Where(face => face.Minimum < 0 &&
            Math.Abs(span - (face.Maximum - face.Minimum)) <= spanTolerance &&
            candidates.All(candidate => EndsOnOpposingFaces(candidate, face))).Select(face => face.Normal);

        // A segment crossing the same parallel faces has their spacing as its length only at normal incidence.
        return ResolveCandidates(origin, x, position, normals, matches);

        bool EndsOnOpposingFaces(ModelBoltFrame frame, RectangularBoltReference.FacePair face)
        {
            double first = RelativeTo(frame.ToModelPoint(member.FirstPoint), member.Origin).Dot(face.Normal);
            double second = RelativeTo(frame.ToModelPoint(member.SecondPoint), member.Origin).Dot(face.Normal);
            return Math.Abs(Math.Min(first, second) - face.Minimum) <= FaceTolerance &&
                Math.Abs(Math.Max(first, second) - face.Maximum) <= FaceTolerance;
        }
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
