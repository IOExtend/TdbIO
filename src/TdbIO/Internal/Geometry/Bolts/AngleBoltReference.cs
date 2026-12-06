namespace TdbIO.Internal;

internal sealed record AngleBoltReference(ModelAngleProfileGeometry Geometry,
    ModelVector3D FirstPoint, ModelVector3D SecondPoint)
{
    internal ModelAngleMemberGeometry Member => Geometry.Member;

    internal static AngleBoltReference? Read(ModelBoltPenetration passage) => Read(passage, null);

    internal static AngleBoltReference? Read(ModelBoltPenetration passage, ProfileCatalogDocument? catalog)
    {
        if (passage.FirstLocalPoint is not { } first || passage.SecondLocalPoint is not { } second ||
            passage.First.Part is not { IsCuttingOperand: false } part ||
            part.ResolveAngleProfileGeometry(catalog) is not { } geometry)
            return null;

        return new(geometry, first, second);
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
            Geometry = Geometry with
            {
                Member = Member with
                {
                    StartCorner = Shift(Member.StartCorner),
                    EndCorner = Shift(Member.EndCorner)
                }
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
        return Opposite(Member.WidthAxis, 0, section.Thickness) &&
            Within(Member.HeightAxis, -Geometry.HeightToe.CenterHeight, -Geometry.Root.CenterHeight) ||
            Opposite(Member.HeightAxis, -section.Thickness, 0) &&
            Within(Member.WidthAxis, Geometry.Root.CenterWidth, Geometry.WidthToe.CenterWidth);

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

    internal IReadOnlyList<BoltFacePassage> Intersect(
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

        double thickness = section.Thickness;
        var root = Geometry.Root;
        var heightToe = Geometry.HeightToe;
        var widthToe = Geometry.WidthToe;
        cut.AtWidth(thickness);
        cut.AtHeight(thickness);
        AddCorner(root);

        if (Geometry.ToeRadius > 0)
        {
            AddCorner(heightToe);
            AddCorner(widthToe);
        }

        var heightAxis = Member.HeightAxis;
        return cut.GetSegments(frame, point, Member.Axis, Member.WidthAxis,
            new ModelVector3D(-heightAxis.X, -heightAxis.Y, -heightAxis.Z), (w, h) =>
            InLegOrRoot(w, h) && InsideToe(w, h, heightToe) && InsideToe(w, h, widthToe));

        void AddCorner(ModelAngleBoundaryArc corner)
        {
            cut.AtWidth(corner.CenterWidth, isFace: false);
            cut.AtHeight(corner.CenterHeight, isFace: false);
            cut.AtCircle(corner.CenterWidth, corner.CenterHeight, corner.Radius);
        }

        bool InLegOrRoot(double w, double h) => w < thickness - tolerance || h < thickness - tolerance ||
            w < root.CenterWidth && h < root.CenterHeight &&
            double.Hypot(root.CenterWidth - w, root.CenterHeight - h) > root.Radius + tolerance;

        bool InsideToe(double w, double h, ModelAngleBoundaryArc toe) =>
            toe.Radius == 0 || w <= toe.CenterWidth || h <= toe.CenterHeight ||
            double.Hypot(w - toe.CenterWidth, h - toe.CenterHeight) < toe.Radius - tolerance;
    }

    private ModelVector3D RelativeTo(ModelVector3D point) => new(
        point.X - Member.StartCorner.X, point.Y - Member.StartCorner.Y, point.Z - Member.StartCorner.Z);
}
