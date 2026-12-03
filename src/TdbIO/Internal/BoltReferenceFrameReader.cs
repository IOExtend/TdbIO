namespace TdbIO.Internal;

internal static class BoltReferenceFrameReader
{
    private const double FaceTolerance = 1e-5;
    private const double AxisTolerance = 1e-6;

    public static ModelBoltFrame? Resolve(ModelBolt bolt)
    {
        if (bolt.StoredPositioning is not { SupportsBoltPlanarOffsets: true, DepthOffset: 0 } position ||
            bolt.FirstPoint is not { } first || bolt.SecondPoint is not { } second ||
            new ModelVector3D(second.X - first.X, second.Y - first.Y, second.Z - first.Z).Unit() is not { } x)
            return null;

        var references = bolt.Penetrations.Where(pass => pass.FirstLocalPoint.HasValue && pass.SecondLocalPoint.HasValue &&
            pass.First.Part?.CenteredPlateGeometry is { Arcs.Count: 0, PositiveFace.Count: >= 3, NegativeFace.Count: >= 3 }).ToArray();
        if (references.Length == 0) return null;

        var normal = references[0].First.Part!.CenteredPlateGeometry!.Normal;
        if (!(Math.Abs(x.Dot(normal)) <= AxisTolerance) || normal.Cross(x).Unit() is not { } y)
            return null;

        var z = x.Cross(y);
        var origin = new ModelVector3D(first.X, first.Y, first.Z);
        ModelBoltFrame forward = CreateFrame(origin, x, y, z, position);
        ModelBoltFrame reverse = CreateFrame(origin, x, Negate(y), Negate(z), position);
        bool forwardMatches = references.All(pass => Matches(forward, pass));
        bool reverseMatches = references.All(pass => Matches(reverse, pass));
        if (forwardMatches == reverseMatches) return null;
        return forwardMatches ? forward : reverse;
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

    private static bool OnFace(ModelVector3D point, IReadOnlyList<ModelVector3D> face, ModelVector3D normal, ModelBoltFrame frame)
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
            if ((y1 > 0) != (y2 > 0) && x1 - y1 * (x2 - x1) / (y2 - y1) > FaceTolerance)
                inside = !inside;
            previous = current;
        }
        return inside;
    }

    private static ModelVector3D RelativeTo(ModelVector3D point, ModelVector3D origin) =>
        new(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z);
}
