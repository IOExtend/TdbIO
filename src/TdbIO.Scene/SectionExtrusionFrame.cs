using IOScene;

namespace TdbIO.Scene;

internal readonly record struct SectionExtrusionFrame(
    Vector3d Start, Vector3d End, Vector3d Axis, Vector3d WidthAxis, Vector3d HeightAxis)
{
    internal const double MetresPerMillimetre = 0.001;

    internal static SectionExtrusionFrame? Create(ModelPart part, ModelPoint start, ModelPoint end, double height, double width)
    {
        if (part.ISectionPlacement is not { } placement || Create(part, start, end) is not { } frame)
            return null;

        const double metres = MetresPerMillimetre;
        Vector3d shift = frame.WidthAxis * (placement.WidthFactor * width * metres)
            - frame.HeightAxis * (placement.HeightFactor * height * metres);
        return frame with { Start = frame.Start + shift, End = frame.End + shift };
    }

    internal static SectionExtrusionFrame? Create(ModelPart part, ModelPoint start, ModelPoint end)
    {
        if (part is not { Type: 2, Subtype: 0, LocalFrame: { } frame })
            return null;
        return Create(frame, start, end);
    }

    internal static SectionExtrusionFrame? Create(ModelPartFrame frame, ModelPoint start, ModelPoint end,
        double referenceEndTolerance = 0)
    {
        const double metres = MetresPerMillimetre;
        var origin = new Vector3d(start.X * metres, start.Y * metres, start.Z * metres);
        var finish = new Vector3d(end.X * metres, end.Y * metres, end.Z * metres);
        var direction = finish - origin;
        if (!(direction.Length >= 1e-6)) return null;

        Vector3d axis = direction.Normalized();
        var storedAxis = Convert(frame.Axes.FirstDirection).Normalized();
        var savedY = Convert(frame.Axes.SecondDirection).Normalized();
        const double directionTolerance = 1e-8;
        if (!(Vector3d.Dot(axis, storedAxis) >= 1 - directionTolerance) ||
            !(Math.Abs(Vector3d.Dot(axis, savedY)) <= directionTolerance))
        {
            // A straight tool can store a reference end slightly off its local extrusion axis.
            double station = Vector3d.Dot(direction, storedAxis);
            Vector3d along = storedAxis * station;
            if (!(referenceEndTolerance > 0 && station >= 1e-6 &&
                (direction - along).Length <= referenceEndTolerance &&
                Math.Abs(Vector3d.Dot(storedAxis, savedY)) <= directionTolerance))
                return null;
            finish = origin + along;
            axis = storedAxis;
        }

        Vector3d widthAxis = Vector3d.Cross(axis, savedY).Normalized();
        Vector3d heightAxis = Vector3d.Cross(axis, widthAxis);
        return new(origin, finish, axis, widthAxis, heightAxis);
    }

    internal SectionExtrusionFrame? WithOffsets(double start, double end, double height, double width)
    {
        var offset = new Vector2d(width, -height);
        Vector3d origin = At(Start, offset) + Axis * (start * MetresPerMillimetre);
        Vector3d finish = At(End, offset) + Axis * (end * MetresPerMillimetre);
        return Vector3d.Dot(finish - origin, Axis) >= 1e-6
            ? this with { Start = origin, End = finish }
            : null;
    }

    internal Vector3d At(Vector3d origin, Vector2d point) =>
        origin + WidthAxis * (point.X * MetresPerMillimetre) + HeightAxis * (point.Y * MetresPerMillimetre);

    private static Vector3d Convert(ModelVector3D value) => new(value.X, value.Y, value.Z);
}
