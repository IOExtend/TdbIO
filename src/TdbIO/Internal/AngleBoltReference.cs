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
        double x = origin.Dot(Member.Axis), dx = frame.AxisZ.Dot(Member.Axis);
        double w = origin.Dot(Member.WidthAxis), dw = frame.AxisZ.Dot(Member.WidthAxis);
        double h = -origin.Dot(Member.HeightAxis), dh = -frame.AxisZ.Dot(Member.HeightAxis);
        var section = Member.Section;
        double length = RelativeTo(Member.EndCorner).Dot(Member.Axis);
        if (BoltAxisInterval.Unbounded.Clip(x, dx, 0, length, tolerance) is not { } axial ||
            axial.Clip(w, dw, 0, section.Width, tolerance) is not { } across ||
            across.Clip(h, dh, 0, section.Height, tolerance) is not { } bounds || !bounds.HasLength(tolerance))
            return [];

        // The parts of the section between the leg planes and the root arc can be classified separately.
        double thickness = section.Thickness, rootCenter = thickness + RootRadius;
        var breaks = new List<double>(8) { bounds.Low, bounds.High };
        AddBreak((thickness - w) / dw);
        AddBreak((thickness - h) / dh);
        AddBreak((rootCenter - w) / dw);
        AddBreak((rootCenter - h) / dh);
        double speed = double.Hypot(dw, dh);
        if (speed > 0)
        {
            double u = dw / speed, v = dh / speed;
            double a = rootCenter - w, b = rootCenter - h;
            double distance = Math.Abs(a * v - b * u);
            if (distance <= RootRadius)
            {
                double center = a * u + b * v;
                double radius = Math.Sqrt((RootRadius - distance) * (RootRadius + distance));
                AddBreak((center - radius) / speed);
                AddBreak((center + radius) / speed);
            }
        }
        breaks.Sort();

        var segments = new List<(ModelVector3D First, ModelVector3D Second)>();
        BoltAxisInterval? current = null;
        for (int i = breaks.Count - 1; i > 0; i--)
        {
            double high = breaks[i], low = breaks[i - 1];
            if (high == low)
                continue;

            double middle = low + (high - low) / 2;
            double mx = x + dx * middle, mw = w + dw * middle, mh = h + dh * middle;
            bool material = mw < thickness - tolerance || mh < thickness - tolerance ||
                mw < rootCenter && mh < rootCenter && double.Hypot(rootCenter - mw, rootCenter - mh) > RootRadius + tolerance;
            if (material && mx > tolerance && mx < length - tolerance &&
                mw > tolerance && mw < section.Width - tolerance && mh > tolerance && mh < section.Height - tolerance)
                current = new(low, current?.High ?? high);
            else
            {
                AddSegment();
                current = null;
            }
        }
        AddSegment();
        return segments;

        void AddBreak(double z)
        {
            if (z > bounds.Low && z < bounds.High)
                breaks.Add(z);
        }

        void AddSegment()
        {
            if (current is { } interval && interval.HasLength(tolerance))
                segments.Add((frame.ToModelPoint(point with { Z = interval.High }), frame.ToModelPoint(point with { Z = interval.Low })));
        }
    }

    private ModelVector3D RelativeTo(ModelVector3D point) => new(
        point.X - Member.StartCorner.X, point.Y - Member.StartCorner.Y, point.Z - Member.StartCorner.Z);
}
