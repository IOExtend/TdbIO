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

        return new(member.StartCenter, first, second, FacesOf(member));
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

    internal BoltFacePassage? Intersect(ModelBoltFrame frame, ModelVector3D point, double tolerance)
        => Intersect(Origin, Faces, frame, point, tolerance);

    internal static BoltFacePassage? Intersect(ModelRectangularMemberGeometry member,
        ModelBoltFrame frame, ModelVector3D point, double tolerance)
        => Intersect(member.StartCenter, FacesOf(member), frame, point, tolerance);

    private static FacePair[] FacesOf(ModelRectangularMemberGeometry member)
    {
        double length = RelativeTo(member.EndCenter, member.StartCenter).Dot(member.Axis);
        double halfHeight = member.Section.Height / 2, halfWidth = member.Section.Width / 2;
        return
        [
            new(member.Axis, 0, length),
            new(member.HeightAxis, -halfHeight, halfHeight),
            new(member.WidthAxis, -halfWidth, halfWidth)
        ];
    }

    private static BoltFacePassage? Intersect(ModelVector3D origin, FacePair[] faces,
        ModelBoltFrame frame, ModelVector3D point, double tolerance)
    {
        var localOrigin = RelativeTo(frame.ToModelPoint(point), origin);
        var interval = BoltAxisInterval.Unbounded;
        foreach (var face in faces)
        {
            double offset = localOrigin.Dot(face.Normal);
            double rate = frame.AxisZ.Dot(face.Normal);
            if (interval.Clip(offset, rate, face.Minimum, face.Maximum, tolerance) is not { } clipped)
                return null;
            interval = clipped;
        }

        if (!interval.HasLength(tolerance))
            return null;
        var (low, high) = interval;

        // A line that only touches an edge or runs along a face does not pass through the prism.
        var middle = RelativeTo(frame.ToModelPoint(point with { Z = low + (high - low) / 2 }), origin);
        foreach (var face in faces)
        {
            double offset = middle.Dot(face.Normal);
            if (!(offset > face.Minimum + tolerance && offset < face.Maximum - tolerance))
                return null;
        }
        var first = frame.ToModelPoint(point with { Z = high });
        var second = frame.ToModelPoint(point with { Z = low });
        return new BoltFacePassage(first, second, FaceNormal(first), FaceNormal(second));

        ModelVector3D? FaceNormal(ModelVector3D endpoint)
        {
            var relative = RelativeTo(endpoint, origin);
            ModelVector3D? normal = null;
            foreach (var face in faces)
            {
                double offset = relative.Dot(face.Normal);
                if (Math.Abs(offset - face.Minimum) > tolerance && Math.Abs(offset - face.Maximum) > tolerance) continue;
                if (normal.HasValue) return null;
                normal = face.Normal;
            }
            return normal;
        }
    }

    private static ModelVector3D RelativeTo(ModelVector3D point, ModelVector3D origin) =>
        new(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z);

    internal readonly record struct FacePair(ModelVector3D Normal, double Minimum, double Maximum);
}
