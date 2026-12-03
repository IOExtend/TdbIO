namespace TdbIO.Internal;

internal static class BoltReferenceFrameReader
{
    private const double FaceTolerance = 1e-5;
    private const double AxisTolerance = 1e-6;

    public static ModelBoltFrame? Resolve(ModelBolt bolt) => Resolve(bolt, out _, allowRectangularMembers: true);

    public static IReadOnlyList<ModelBoltPlatePassage> ResolvePlatePassages(ModelBolt bolt)
    {
        if (bolt.StoredPointList?.Points is not { Count: > 0 } points)
            return [];

        if (Resolve(bolt, out var references) is not { } frame)
            return [];

        var parts = references.Select(pass => pass.First.Part!).Where(part => !part.IsCuttingOperand)
            .DistinctBy(part => part.Id).ToArray();
        var passages = new List<ModelBoltPlatePassage>();
        for (int index = 0; index < points.Count; index++)
        {
            var point = points[index];
            if (point is not { Code: 0, Position.Z: 0 } || point.Parameters != default)
                continue;

            foreach (var part in parts)
            {
                if (IntersectPlate(frame, point.Position, part.CenteredPlateGeometry!) is { } ends)
                    passages.Add(new(index, part, ends.First, ends.Second));
            }
        }
        return passages.AsReadOnly();
    }

    private static ModelBoltFrame? Resolve(ModelBolt bolt, out ModelBoltPenetration[] references,
        bool allowRectangularMembers = false)
    {
        references = [];
        if (bolt.StoredPositioning is not { SupportsBoltPlanarOffsets: true, DepthOffset: 0 } position ||
            bolt.FirstPoint is not { } first || bolt.SecondPoint is not { } second ||
            new ModelVector3D(second.X - first.X, second.Y - first.Y, second.Z - first.Z).Unit() is not { } x)
            return null;

        references = bolt.Penetrations.Where(pass => pass.FirstLocalPoint.HasValue && pass.SecondLocalPoint.HasValue &&
            pass.First.Part?.CenteredPlateGeometry is { Arcs.Count: 0, PositiveFace.Count: >= 3, NegativeFace.Count: >= 3 }).ToArray();
        var origin = new ModelVector3D(first.X, first.Y, first.Z);
        if (references.Length != 0)
        {
            var plates = references;
            return ResolveCandidates(origin, x, position, [plates[0].First.Part!.CenteredPlateGeometry!.Normal],
                frame => plates.All(pass => Matches(frame, pass)));
        }
        if (!allowRectangularMembers)
            return null;

        var members = bolt.Penetrations.Select(RectangularBoltReference.Read).OfType<RectangularBoltReference>().ToArray();
        return members.Length == 0 ? null :
            ResolveCandidates(origin, x, position, members[0].Faces.Select(face => face.Normal),
                frame => members.All(member => member.Matches(frame, FaceTolerance, AxisTolerance)));
    }

    private static ModelBoltFrame? ResolveCandidates(ModelVector3D origin, ModelVector3D x, PositioningRow position,
        IEnumerable<ModelVector3D> normals, Func<ModelBoltFrame, bool> matches)
    {
        ModelBoltFrame? result = null;
        foreach (var normal in normals)
        {
            if (!(Math.Abs(x.Dot(normal)) <= AxisTolerance) || normal.Cross(x).Unit() is not { } y)
                continue;

            var z = x.Cross(y);
            var forward = CreateFrame(origin, x, y, z, position);
            var reverse = CreateFrame(origin, x, Negate(y), Negate(z), position);
            bool forwardMatches = matches(forward), reverseMatches = matches(reverse);
            if (forwardMatches && reverseMatches || result.HasValue && (forwardMatches || reverseMatches))
                return null;
            if (forwardMatches || reverseMatches)
                result = forwardMatches ? forward : reverse;
        }
        return result;
    }

    private static ModelBoltFrame CreateFrame(ModelVector3D origin, ModelVector3D x, ModelVector3D y, ModelVector3D z,
        PositioningRow position)
    {
        var axes = new ModelBoltFrame(origin, x, y, z);
        return axes with { Origin = axes.ToModelPoint(new(position.Field4, position.PlaneOffset, 0)) };
    }

    private static ModelVector3D Negate(ModelVector3D v) => new(-v.X, -v.Y, -v.Z);

    private static bool Matches(ModelBoltFrame frame, ModelBoltPenetration pass)
    {
        var plate = pass.First.Part!.CenteredPlateGeometry!;
        if (!(Math.Abs(Math.Abs(frame.AxisZ.Dot(plate.Normal)) - 1) <= AxisTolerance))
            return false;

        var a = frame.ToModelPoint(pass.FirstLocalPoint!.Value);
        var b = frame.ToModelPoint(pass.SecondLocalPoint!.Value);
        return OnFace(a, plate.NegativeFace, plate.Normal, frame) && OnFace(b, plate.PositiveFace, plate.Normal, frame) ||
            OnFace(a, plate.PositiveFace, plate.Normal, frame) && OnFace(b, plate.NegativeFace, plate.Normal, frame);
    }

    private static (ModelVector3D First, ModelVector3D Second)? IntersectPlate(
        ModelBoltFrame frame, ModelVector3D point, ModelPlateGeometry plate)
    {
        var normal = plate.Normal;
        // The projected boundary moves by at most this amount between the two faces.
        // Keep the entire axis segment inside the plate, including for a concave contour.
        double lateralShift = plate.Thickness * double.Hypot(normal.Dot(frame.AxisX), normal.Dot(frame.AxisY));
        if (!(lateralShift <= FaceTolerance))
            return null;

        var origin = frame.ToModelPoint(point);
        double alignment = frame.AxisZ.Dot(normal);
        double negativeZ = RelativeTo(plate.NegativeFace[0], origin).Dot(normal) / alignment;
        double positiveZ = RelativeTo(plate.PositiveFace[0], origin).Dot(normal) / alignment;
        var negative = frame.ToModelPoint(point with { Z = negativeZ });
        var positive = frame.ToModelPoint(point with { Z = positiveZ });
        if (negativeZ == positiveZ ||
            !OnFace(negative, plate.NegativeFace, normal, frame, requireInterior: true) ||
            !OnFace(positive, plate.PositiveFace, normal, frame, requireInterior: true))
            return null;

        return positiveZ > negativeZ ? (positive, negative) : (negative, positive);
    }

    private static bool OnFace(ModelVector3D point, IReadOnlyList<ModelVector3D> face, ModelVector3D normal,
        ModelBoltFrame frame, bool requireInterior = false)
    {
        var displacement = RelativeTo(face[0], point);
        if (!(Math.Abs(displacement.Dot(normal)) <= FaceTolerance))
            return false;

        bool inside = false;
        var previous = RelativeTo(face[^1], point);
        foreach (var vertex in face)
        {
            var current = RelativeTo(vertex, point);
            double x1 = previous.Dot(frame.AxisX), y1 = previous.Dot(frame.AxisY);
            double x2 = current.Dot(frame.AxisX), y2 = current.Dot(frame.AxisY);
            if (requireInterior && IsNearEdge(x1, y1, x2, y2))
                return false;
            if ((y1 > 0) != (y2 > 0) && x1 - y1 * (x2 - x1) / (y2 - y1) > FaceTolerance)
                inside = !inside;
            previous = current;
        }
        return inside;
    }

    private static bool IsNearEdge(double x1, double y1, double x2, double y2)
    {
        double dx = x2 - x1, dy = y2 - y1;
        double lengthSquared = dx * dx + dy * dy;
        double t = lengthSquared > 0 ? Math.Clamp(-(x1 * dx + y1 * dy) / lengthSquared, 0, 1) : 0;
        return double.Hypot(x1 + t * dx, y1 + t * dy) <= FaceTolerance;
    }

    private static ModelVector3D RelativeTo(ModelVector3D point, ModelVector3D origin) =>
        new(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z);
}
