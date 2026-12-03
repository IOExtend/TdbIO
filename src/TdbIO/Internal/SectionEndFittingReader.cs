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
