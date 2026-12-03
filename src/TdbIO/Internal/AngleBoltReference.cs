namespace TdbIO.Internal;

internal sealed record AngleBoltReference(ModelAngleMemberGeometry Member, double RootRadius,
    ModelVector3D FirstPoint, ModelVector3D SecondPoint)
{
    internal static AngleBoltReference? Read(ModelBoltPenetration passage)
    {
        if (passage.FirstLocalPoint is not { } first || passage.SecondLocalPoint is not { } second ||
            passage.First.Part is not { IsCuttingOperand: false } part ||
            part.ResolveAngleMemberGeometry() is not { ParametricRootRadius: { } root } member)
            return null;

        return new(member, root, first, second);
    }

    internal bool Matches(ModelBoltFrame frame, double faceTolerance, double axisTolerance)
    {
        var first = RelativeTo(frame.ToModelPoint(FirstPoint));
        var second = RelativeTo(frame.ToModelPoint(SecondPoint));
        double length = RelativeTo(Member.EndCorner).Dot(Member.Axis);
        if (!Within(Member.Axis, 0, length))
            return false;

        var section = Member.Section;
        double flatStart = section.Thickness + RootRadius;
        return Opposite(Member.WidthAxis, 0, section.Thickness) && Within(Member.HeightAxis, -section.Height, -flatStart) ||
            Opposite(Member.HeightAxis, -section.Thickness, 0) && Within(Member.WidthAxis, flatStart, section.Width);

        bool Within(ModelVector3D axis, double low, double high)
        {
            double a = first.Dot(axis), b = second.Dot(axis);
            return Math.Min(a, b) > low + faceTolerance && Math.Max(a, b) < high - faceTolerance;
        }

        bool Opposite(ModelVector3D axis, double low, double high)
        {
            double a = first.Dot(axis), b = second.Dot(axis);
            return Math.Abs(Math.Abs(frame.AxisZ.Dot(axis)) - 1) <= axisTolerance &&
                Math.Abs(Math.Min(a, b) - low) <= faceTolerance && Math.Abs(Math.Max(a, b) - high) <= faceTolerance;
        }
    }

    internal IReadOnlyList<(ModelVector3D First, ModelVector3D Second)> Intersect(
        ModelBoltFrame frame, ModelVector3D point, double tolerance)
    {
        var origin = RelativeTo(frame.ToModelPoint(point));
        var local = new ModelVector3D(origin.Dot(Member.Axis), origin.Dot(Member.WidthAxis), -origin.Dot(Member.HeightAxis));
        var direction = new ModelVector3D(frame.AxisZ.Dot(Member.Axis), frame.AxisZ.Dot(Member.WidthAxis), -frame.AxisZ.Dot(Member.HeightAxis));
        var section = Member.Section;
        double length = RelativeTo(Member.EndCorner).Dot(Member.Axis);
        if (StraightSectionBoltIntersection.Clip(local, direction, default, new(length, section.Width, section.Height), tolerance)
            is not { } cut)
            return [];

        double thickness = section.Thickness, rootCenter = thickness + RootRadius;
        cut.AtWidth(thickness);
        cut.AtHeight(thickness);
        cut.AtWidth(rootCenter);
        cut.AtHeight(rootCenter);
        cut.AtCircle(rootCenter, rootCenter, RootRadius);
        return cut.GetSegments(frame, point, (w, h) => w < thickness - tolerance || h < thickness - tolerance ||
            w < rootCenter && h < rootCenter && double.Hypot(rootCenter - w, rootCenter - h) > RootRadius + tolerance);
    }

    private ModelVector3D RelativeTo(ModelVector3D point) => new(
        point.X - Member.StartCorner.X, point.Y - Member.StartCorner.Y, point.Z - Member.StartCorner.Z);
}
