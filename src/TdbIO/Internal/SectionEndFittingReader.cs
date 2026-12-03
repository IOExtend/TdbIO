namespace TdbIO.Internal;

internal static class SectionEndFittingReader
{
    private const double PositionTolerance = 1e-6;
    private const double DirectionTolerance = 1e-8;

    internal static ModelEndFittings? Read(ModelPart part)
    {
        if (StraightMemberFrameReader.ReadReferenceFrame(part) is not { } frame)
            return null;

        double middle = Difference(frame.End, frame.Start).Dot(frame.Axis) / 2;
        EndFitting first = default, last = default;
        foreach (var operation in part.PlaneOperations)
        {
            if (!operation.IsFitting) continue;
            double projection = operation.Normal.Dot(frame.Axis);
            if (Math.Abs(projection) <= DirectionTolerance) continue;
            double station = Difference(operation.Origin, frame.Start).Dot(operation.Normal) / projection;
            if (!double.IsFinite(station) || Math.Abs(station - middle) <= PositionTolerance)
                return null;
            if (station < middle) first = first.Add(operation);
            else last = last.Add(operation);
        }

        return new(first.Resolved, last.Resolved);
    }

    internal static ModelFittedTaperedSectionGeometry? ReadTaperedI(ModelPart part)
    {
        if (StraightMemberFrameReader.ReadTaperedI(part) is not { } member || Read(part) is not { } fittings)
            return null;

        var axis = member.Axis;
        var first = fittings.Start;
        var last = fittings.End;
        var firstNormal = ForwardNormal(first, axis);
        var lastNormal = ForwardNormal(last, axis);
        if (first is null && last is null)
            return new(axis, member.StartContour, member.EndContour, Negate(firstNormal), lastNormal);

        var reference = Difference(member.EndReference, member.StartReference);
        double length = double.Hypot(double.Hypot(reference.X, reference.Y), reference.Z);
        const double minimumLength = 0.001;
        var near = new ModelVector3D[member.StartContour.Count];
        var far = new ModelVector3D[member.EndContour.Count];
        // Extend or trim the original loft along its corresponding edges.
        for (int i = 0; i < near.Length; i++)
        {
            var start = member.StartContour[i];
            var end = member.EndContour[i];
            var edge = Difference(end, start);
            double a = first is null ? 0 : Intersection(first.Origin, firstNormal, start, edge);
            double b = last is null ? 1 : Intersection(last.Origin, lastNormal, start, edge);
            if (!double.IsFinite(a) || !double.IsFinite(b) || !((b - a) * length >= minimumLength))
                return null;

            near[i] = first is null ? start : At(start, edge, a);
            far[i] = last is null ? end : At(start, edge, b);
            if (!IsFinite(near[i]) || !IsFinite(far[i])) return null;
        }

        return new(axis, Array.AsReadOnly(near), Array.AsReadOnly(far), Negate(firstNormal), lastNormal);

        static double Intersection(ModelVector3D origin, ModelVector3D normal, ModelVector3D start, ModelVector3D edge)
        {
            double advance = edge.Dot(normal);
            double edgeLength = double.Hypot(double.Hypot(edge.X, edge.Y), edge.Z);
            return advance > DirectionTolerance * edgeLength
                ? Difference(origin, start).Dot(normal) / advance
                : double.NaN;
        }

        static ModelVector3D At(ModelVector3D start, ModelVector3D edge, double t) =>
            new(start.X + edge.X * t, start.Y + edge.Y * t, start.Z + edge.Z * t);

        static ModelVector3D ForwardNormal(ModelPlaneOperation? fitting, ModelVector3D axis)
        {
            if (fitting is null) return axis;
            return fitting.Normal.Dot(axis) > 0 ? fitting.Normal : Negate(fitting.Normal);
        }

        static ModelVector3D Negate(ModelVector3D normal) => new(-normal.X, -normal.Y, -normal.Z);
        static bool IsFinite(ModelVector3D point) =>
            double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z);
    }

    private static bool Coincides(ModelPlaneOperation first, ModelPlaneOperation second)
    {
        const double planeAngleTolerance = 1e-10;
        var cross = first.Normal.Cross(second.Normal);
        var offset = Difference(first.Origin, second.Origin);
        return cross.Dot(cross) <= planeAngleTolerance * planeAngleTolerance &&
            Math.Abs(offset.Dot(first.Normal)) <= PositionTolerance &&
            Math.Abs(offset.Dot(second.Normal)) <= PositionTolerance;
    }

    private static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private readonly record struct EndFitting(ModelPlaneOperation? Plane, bool Conflicts)
    {
        internal ModelPlaneOperation? Resolved => Conflicts ? null : Plane;

        internal EndFitting Add(ModelPlaneOperation plane) => Plane is { } previous
            ? this with { Conflicts = Conflicts || !Coincides(previous, plane) }
            : new(plane, false);
    }
}
