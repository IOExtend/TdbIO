namespace TdbIO.Internal;

internal sealed record AngleBoltReference(ModelAngleMemberGeometry Member, double RootRadius, double ToeRadius,
    ModelVector3D FirstPoint, ModelVector3D SecondPoint)
{
    internal static AngleBoltReference? Read(ModelBoltPenetration passage) => Read(passage, null);

    internal static AngleBoltReference? Read(ModelBoltPenetration passage, ProfileCatalogDocument? catalog)
    {
        if (passage.FirstLocalPoint is not { } first || passage.SecondLocalPoint is not { } second ||
            passage.First.Part is not { IsCuttingOperand: false } part ||
            part.ResolveAngleMemberGeometry() is not { } member)
            return null;

        if (catalog is not null && catalog.TryGetAngleSection(part.Profile, out var angle) && angle.Section == member.Section)
            return new(member, angle.RootRadius, angle.ToeRadius, first, second);

        return member.ParametricRootRadius is { } root ? new(member, root, 0, first, second) : null;
    }

    internal AngleBoltReference WithStoredWidthCenter(ModelPart part, double faceTolerance)
    {
        if (part.LocalFrame is not { } local)
            return this;

        const double placementTolerance = 0.001;
        var displacement = RelativeTo(local.Origin);
        double station = displacement.Dot(Member.Axis);
        double heightError = displacement.Dot(Member.HeightAxis) + Member.Section.Height / 2;
        double widthError = displacement.Dot(Member.WidthAxis) - Member.Section.Width / 2;

        // Use K10 only when its saved origin agrees with the section's envelope center.
        // The width coordinate can retain a shift omitted from the nominal placement.
        if (!(Math.Abs(station) <= placementTolerance && Math.Abs(heightError) <= placementTolerance &&
            Math.Abs(widthError) <= placementTolerance + faceTolerance) || widthError == 0)
            return this;

        return this with
        {
            Member = Member with
            {
                StartCorner = Shift(Member.StartCorner),
                EndCorner = Shift(Member.EndCorner)
            }
        };

        ModelVector3D Shift(ModelVector3D point) => new(
            point.X + Member.WidthAxis.X * widthError,
            point.Y + Member.WidthAxis.Y * widthError,
            point.Z + Member.WidthAxis.Z * widthError);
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
        return Opposite(Member.WidthAxis, 0, section.Thickness) &&
            Within(Member.HeightAxis, ToeRadius - section.Height, -flatStart) ||
            Opposite(Member.HeightAxis, -section.Thickness, 0) &&
            Within(Member.WidthAxis, flatStart, section.Width - ToeRadius);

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

        double toeInner = thickness - ToeRadius, toeHeight = section.Height - ToeRadius, toeWidth = section.Width - ToeRadius;
        if (ToeRadius > 0)
        {
            cut.AtWidth(toeInner);
            cut.AtHeight(toeInner);
            cut.AtWidth(toeWidth);
            cut.AtHeight(toeHeight);
            cut.AtCircle(toeInner, toeHeight, ToeRadius);
            cut.AtCircle(toeWidth, toeInner, ToeRadius);
        }

        return cut.GetSegments(frame, point, (w, h) =>
            InLegOrRoot(w, h) && InsideToe(w, h, toeInner, toeHeight) && InsideToe(w, h, toeWidth, toeInner));

        bool InLegOrRoot(double w, double h) => w < thickness - tolerance || h < thickness - tolerance ||
            w < rootCenter && h < rootCenter && double.Hypot(rootCenter - w, rootCenter - h) > RootRadius + tolerance;

        bool InsideToe(double w, double h, double centerW, double centerH) =>
            ToeRadius == 0 || w <= centerW || h <= centerH || double.Hypot(w - centerW, h - centerH) < ToeRadius - tolerance;
    }

    private ModelVector3D RelativeTo(ModelVector3D point) => new(
        point.X - Member.StartCorner.X, point.Y - Member.StartCorner.Y, point.Z - Member.StartCorner.Z);
}
