namespace TdbIO.Internal;

internal sealed record ISectionBoltReference(ModelISectionMemberGeometry Member,
    ModelVector3D FirstPoint, ModelVector3D SecondPoint, double RoundRadius = 0)
{
    internal static ISectionBoltReference? Read(ModelBoltPenetration passage, ProfileCatalogDocument catalog,
        double? roundDiameter = null)
    {
        if (passage.FirstLocalPoint is not { } first || passage.SecondLocalPoint is not { } second ||
            passage.First.Part is not { IsCuttingOperand: false } part ||
            part.ResolveISectionMemberGeometry(catalog) is not { } member)
            return null;

        double radius = IsPlainRound(passage.First) && IsPlainRound(passage.Second) ? roundDiameter.GetValueOrDefault() / 2 : 0;
        return new(member, first, second, radius);

        static bool IsPlainRound(ModelBoltHole hole) =>
            hole is { LongHoleDir: 0, LongHoleType: 0, ShorteningLength: 0 };
    }

    internal bool Matches(ModelBoltFrame frame, double faceTolerance, double axisTolerance)
    {
        var first = RelativeTo(frame.ToModelPoint(FirstPoint));
        var second = RelativeTo(frame.ToModelPoint(SecondPoint));
        if (!Within(Member.Axis, 0, RelativeTo(Member.EndCenter).Dot(Member.Axis)))
            return false;

        var section = Member.Section;
        double height = section.Height / 2, width = section.Width / 2;
        double web = section.WebThickness / 2, inner = height - section.FlangeThickness;
        double filletWidth = web + section.RootRadius, filletHeight = inner - section.RootRadius;
        if (Opposite(Member.WidthAxis, -web, web) && Within(Member.HeightAxis, -filletHeight, filletHeight) ||
            RoundRadius > 0 && MatchesNominalWeb(frame, first, second, inner, web, faceTolerance, axisTolerance))
            return true;

        return (Opposite(Member.HeightAxis, inner, height) || Opposite(Member.HeightAxis, -height, -inner)) &&
            (Within(Member.WidthAxis, filletWidth, width) || Within(Member.WidthAxis, -width, -filletWidth));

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
        ModelBoltFrame frame, ModelVector3D point, double tolerance, bool includeNominalWeb = false,
        bool limitSlotToReference = false)
    {
        var origin = Local(RelativeTo(frame.ToModelPoint(point)));
        var direction = Local(frame.AxisZ);
        var section = Member.Section;
        double height = section.Height / 2, width = section.Width / 2;
        double length = RelativeTo(Member.EndCenter).Dot(Member.Axis);
        double web = section.WebThickness / 2, inner = height - section.FlangeThickness, radius = section.RootRadius;
        double filletWidth = web + radius, filletHeight = inner - radius;
        if (includeNominalWeb && RoundRadius > 0 && radius > 0 &&
            Math.Abs(RelativeTo(frame.ToModelPoint(FirstPoint)).Dot(Member.HeightAxis)) >= filletHeight - tolerance &&
            MatchesNominalWeb(frame, RelativeTo(frame.ToModelPoint(FirstPoint)), RelativeTo(frame.ToModelPoint(SecondPoint)),
                inner, web, tolerance, axisTolerance: 1e-6))
            return IntersectNominalWeb(frame, point, origin, direction, length, WebHeightLimit(frame, inner), web, tolerance);

        if (StraightSectionBoltIntersection.Clip(origin, direction, new(0, -width, -height), new(length, width, height), tolerance)
            is not { } cut)
            return [];
        cut.AtWidth(-web);
        cut.AtWidth(web);
        cut.AtHeight(-inner);
        cut.AtHeight(inner);
        cut.AtWidth(-filletWidth, isFace: false);
        cut.AtWidth(filletWidth, isFace: false);
        cut.AtHeight(-filletHeight, isFace: false);
        cut.AtHeight(filletHeight, isFace: false);
        cut.AtCircle(-filletWidth, -filletHeight, radius);
        cut.AtCircle(-filletWidth, filletHeight, radius);
        cut.AtCircle(filletWidth, -filletHeight, radius);
        cut.AtCircle(filletWidth, filletHeight, radius);
        var segments = cut.GetSegments(frame, point, Member.Axis, Member.WidthAxis, Member.HeightAxis, (w, h) =>
        {
            double u = Math.Abs(w), v = Math.Abs(h);
            return u < web - tolerance || v > inner + tolerance ||
                u < filletWidth && v > filletHeight && double.Hypot(filletWidth - u, v - filletHeight) > radius + tolerance;
        });
        if (!limitSlotToReference || segments.Count < 2 ||
            !(Math.Abs(Math.Abs(direction.Z) - 1) <= 1e-6))
            return segments;

        // A saved flange pair identifies which flange receives the special hole.
        double firstHeight = RelativeTo(frame.ToModelPoint(FirstPoint)).Dot(Member.HeightAxis);
        double secondHeight = RelativeTo(frame.ToModelPoint(SecondPoint)).Dot(Member.HeightAxis);
        if (Math.Min(Math.Abs(firstHeight), Math.Abs(secondHeight)) < inner - tolerance || firstHeight * secondHeight <= 0)
            return segments;
        return segments.Where(segment => RelativeTo(segment.First).Dot(Member.HeightAxis) * firstHeight > 0).ToArray();
    }

    private bool MatchesNominalWeb(ModelBoltFrame frame, ModelVector3D first, ModelVector3D second, double inner,
        double web, double faceTolerance, double axisTolerance)
    {
        double a = first.Dot(Member.WidthAxis), b = second.Dot(Member.WidthAxis);
        const double placementTolerance = 0.001;
        // Independently saved member and bolt placement can shift both boundaries by the same amount.
        if (!(Math.Abs(Math.Abs(frame.AxisZ.Dot(Member.WidthAxis)) - 1) <= axisTolerance &&
            Math.Abs(Math.Abs(a - b) - 2 * web) <= faceTolerance && Math.Abs((a + b) / 2) <= placementTolerance))
            return false;

        double limit = Member.Section.RootRadius > 0 ? WebHeightLimit(frame, inner) : inner;
        return Math.Abs(first.Dot(Member.HeightAxis)) < limit - faceTolerance &&
            Math.Abs(second.Dot(Member.HeightAxis)) < limit - faceTolerance;
    }

    private double WebHeightLimit(ModelBoltFrame frame, double inner)
    {
        // The center can lie just beyond the web when the projected drill still reaches it.
        var heightAxis = Member.HeightAxis;
        var widthAxis = Member.WidthAxis;
        double slope = frame.AxisZ.Dot(heightAxis) / frame.AxisZ.Dot(widthAxis);
        double reach = RoundRadius * double.Hypot(frame.AxisX.Dot(heightAxis) - slope * frame.AxisX.Dot(widthAxis),
            frame.AxisY.Dot(heightAxis) - slope * frame.AxisY.Dot(widthAxis));
        return Math.Min(Member.Section.Height / 2, inner + reach);
    }

    private IReadOnlyList<BoltFacePassage> IntersectNominalWeb(ModelBoltFrame frame, ModelVector3D point,
        ModelVector3D origin, ModelVector3D direction, double length, double heightLimit, double web, double tolerance)
    {
        double a = (-web - origin.Y) / direction.Y;
        double b = (web - origin.Y) / direction.Y;
        double first = Math.Max(a, b), second = Math.Min(a, b);
        if (!IsInsideWeb(first) || !IsInsideWeb(second))
            return [];

        var normal = Member.WidthAxis;
        return [new(frame.ToModelPoint(point with { Z = first }), frame.ToModelPoint(point with { Z = second }),
            normal, normal, ModelBoltPassageSource.ISectionWebFillet)];

        bool IsInsideWeb(double z)
        {
            double station = origin.X + direction.X * z;
            double height = origin.Z + direction.Z * z;
            return station > tolerance && station < length - tolerance && Math.Abs(height) < heightLimit - tolerance;
        }
    }

    private ModelVector3D RelativeTo(ModelVector3D point) => new(
        point.X - Member.StartCenter.X, point.Y - Member.StartCenter.Y, point.Z - Member.StartCenter.Z);

    private ModelVector3D Local(ModelVector3D vector) =>
        new(vector.Dot(Member.Axis), vector.Dot(Member.WidthAxis), vector.Dot(Member.HeightAxis));
}
