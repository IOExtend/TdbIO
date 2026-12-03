namespace TdbIO.Internal;

internal sealed record RectangularBoltReference(
    ModelVector3D Origin, ModelVector3D FirstPoint, ModelVector3D SecondPoint, RectangularBoltReference.FacePair[] Faces)
{
    internal static RectangularBoltReference? Read(ModelBoltPenetration passage)
    {
        if (passage.FirstLocalPoint is not { } first || passage.SecondLocalPoint is not { } second ||
            passage.First.Part is not { IsCuttingOperand: false } part ||
            part.ResolveRectangularMemberGeometry() is not { } member)
            return null;

        double length = RelativeTo(member.EndCenter, member.StartCenter).Dot(member.Axis);
        double halfHeight = member.Section.Height / 2, halfWidth = member.Section.Width / 2;
        return new(member.StartCenter, first, second,
        [
            new(member.Axis, 0, length),
            new(member.HeightAxis, -halfHeight, halfHeight),
            new(member.WidthAxis, -halfWidth, halfWidth)
        ]);
    }

    internal bool Matches(ModelBoltFrame frame, double faceTolerance, double axisTolerance)
    {
        var first = RelativeTo(frame.ToModelPoint(FirstPoint), Origin);
        var second = RelativeTo(frame.ToModelPoint(SecondPoint), Origin);
        bool opposing = false;
        foreach (var face in Faces)
        {
            double a = first.Dot(face.Normal), b = second.Dot(face.Normal);
            double low = Math.Min(a, b), high = Math.Max(a, b);
            if (!(low >= face.Minimum - faceTolerance && high <= face.Maximum + faceTolerance))
                return false;

            if (Math.Abs(Math.Abs(frame.AxisZ.Dot(face.Normal)) - 1) <= axisTolerance &&
                Math.Abs(low - face.Minimum) <= faceTolerance && Math.Abs(high - face.Maximum) <= faceTolerance)
                opposing = true;
        }
        return opposing;
    }

    internal (ModelVector3D First, ModelVector3D Second)? Intersect(ModelBoltFrame frame, ModelVector3D point, double tolerance)
    {
        var localOrigin = RelativeTo(frame.ToModelPoint(point), Origin);
        double low = double.NegativeInfinity, high = double.PositiveInfinity;
        foreach (var face in Faces)
        {
            double offset = localOrigin.Dot(face.Normal);
            double rate = frame.AxisZ.Dot(face.Normal);
            if (rate == 0)
            {
                if (!(offset > face.Minimum + tolerance && offset < face.Maximum - tolerance))
                    return null;
                continue;
            }

            double a = (face.Minimum - offset) / rate, b = (face.Maximum - offset) / rate;
            low = Math.Max(low, Math.Min(a, b));
            high = Math.Min(high, Math.Max(a, b));
        }

        if (!double.IsFinite(low) || !double.IsFinite(high) || !(high - low > tolerance))
            return null;

        // A line that only touches an edge or runs along a face does not pass through the prism.
        var middle = RelativeTo(frame.ToModelPoint(point with { Z = low + (high - low) / 2 }), Origin);
        foreach (var face in Faces)
        {
            double offset = middle.Dot(face.Normal);
            if (!(offset > face.Minimum + tolerance && offset < face.Maximum - tolerance))
                return null;
        }
        return (frame.ToModelPoint(point with { Z = high }), frame.ToModelPoint(point with { Z = low }));
    }

    private static ModelVector3D RelativeTo(ModelVector3D point, ModelVector3D origin) =>
        new(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z);

    internal readonly record struct FacePair(ModelVector3D Normal, double Minimum, double Maximum);
}
