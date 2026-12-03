namespace TdbIO.Internal;

internal static class GeneratedReinforcementAxesReader
{
    private const double PlaneTolerance = 1e-6;
    private const double SpacingTolerance = 1e-4;

    internal static ModelGeneratedReinforcementAxes? Read(ModelGeneratedReinforcementGroup group)
    {
        int count = group.Members.Count;
        if (count < 2 || group.StoredBounds is not { } bounds || group.StoredPlaneOperationCount != 0 ||
            group.Source is not { StoredSubtype9Definition: { StoredFrame: { } frame } definition } source ||
            source.PlaneOperations.Count != source.StoredPlaneOperationCount ||
            definition.Elements8 is not [{ Points: { Count: 4 } face }] ||
            definition.Elements12 is not [{ Points: [var first, var last],
                StoredSettings: { Field20: 1, Field24: 1, Values: [_, _, var spacing] } }] ||
            !double.IsFinite(spacing) || spacing <= 0 ||
            Math.Abs(frame.AxisX.Dot(frame.AxisY)) > PlaneTolerance)
            return null;

        var min = bounds.Min;
        var max = bounds.Max;
        double span = max.X - min.X;
        if (!IsGuide(first, last, min.X, max.X) || !ContainsFaceRange(face, bounds) ||
            !(Math.Abs(max.Y - min.Y) <= PlaneTolerance) ||
            !(span > (count - 2) * spacing + SpacingTolerance && span <= (count - 1) * spacing + SpacingTolerance))
            return null;

        var start = frame.ToModelPoint(new ModelVector3D(min.X, min.Y, min.Z));
        var end = frame.ToModelPoint(new ModelVector3D(min.X, min.Y, max.Z));
        var lastOffset = Along(frame.AxisX, span);
        var lastStart = Add(start, lastOffset);
        var lastEnd = Add(end, lastOffset);
        if (!Finite(start) || !Finite(end) || !Finite(lastStart) || !Finite(lastEnd) || start == end)
            return null;

        foreach (var cut in source.PlaneOperations)
        {
            if (cut.IsFitting || !IsOnRetainedSide(start, cut) || !IsOnRetainedSide(end, cut) ||
                !IsOnRetainedSide(lastStart, cut) || !IsOnRetainedSide(lastEnd, cut))
                return null;
        }

        var path = new ModelReinforcementPath([start, end], []);
        var offsets = new ModelVector3D[count];
        for (int i = 0; i < offsets.Length - 1; i++)
            offsets[i] = Along(frame.AxisX, i * spacing);
        offsets[^1] = lastOffset;
        return new ModelGeneratedReinforcementAxes(path, new ModelReinforcementGroupPlacement(Array.AsReadOnly(offsets)));
    }

    private static bool IsGuide(GeometryListPoint first, GeometryListPoint last, double min, double max) =>
        ReinforcementContourSectionReader.IsStraightVertex(first) && ReinforcementContourSectionReader.IsStraightVertex(last) &&
        last.Position.X > first.Position.X &&
        Math.Abs(last.Position.Y - first.Position.Y) <= PlaneTolerance &&
        Math.Abs(last.Position.Z - first.Position.Z) <= PlaneTolerance &&
        min >= first.Position.X - SpacingTolerance && max <= last.Position.X + SpacingTolerance;

    private static bool ContainsFaceRange(IReadOnlyList<GeometryListPoint> face, ReinforcementGroupBounds bounds)
    {
        double minX = face.Min(point => point.Position.X), maxX = face.Max(point => point.Position.X);
        double minZ = face.Min(point => point.Position.Z), maxZ = face.Max(point => point.Position.Z);
        if (!(bounds.Max.Z > bounds.Min.Z && bounds.Min.Z >= minZ - SpacingTolerance &&
              bounds.Max.Z <= maxZ + SpacingTolerance && bounds.Min.X >= minX - SpacingTolerance &&
              bounds.Max.X <= maxX + SpacingTolerance) ||
            !(maxX - minX > PlaneTolerance && maxZ - minZ > PlaneTolerance))
            return false;

        int corners = 0;
        for (int i = 0; i < face.Count; i++)
        {
            var point = face[i].Position;
            var next = face[(i + 1) % face.Count].Position;
            if (!ReinforcementContourSectionReader.IsStraightVertex(face[i]) || !Near(point.Y, face[0].Position.Y) ||
                Near(point.X, next.X) == Near(point.Z, next.Z) ||
                (!Near(point.X, minX) && !Near(point.X, maxX)) ||
                (!Near(point.Z, minZ) && !Near(point.Z, maxZ)))
                return false;

            int corner = (Near(point.X, minX) ? 0 : 1) + (Near(point.Z, minZ) ? 0 : 2);
            corners |= 1 << corner;
        }
        return corners == 0b1111;
    }

    private static bool IsOnRetainedSide(ModelVector3D point, ModelPlaneOperation cut)
    {
        var origin = cut.Origin;
        return new ModelVector3D(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z).Dot(cut.Normal) < -PlaneTolerance;
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= PlaneTolerance;

    private static bool Finite(ModelVector3D point) =>
        double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z);

    private static ModelVector3D Along(ModelVector3D axis, double distance) =>
        new(axis.X * distance, axis.Y * distance, axis.Z * distance);

    private static ModelVector3D Add(ModelVector3D a, ModelVector3D b) =>
        new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
}
