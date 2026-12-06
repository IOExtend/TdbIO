namespace TdbIO.Internal;

internal sealed record ISectionBoltReference(ModelISectionMemberGeometry Member,
    ModelVector3D FirstPoint, ModelVector3D SecondPoint, double RoundRadius = 0, bool FullWidthSlot = false)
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

    internal ISectionBoltReference WithFullWidthSlot(IEnumerable<ModelBoltPenetration> pairs)
    {
        const double tolerance = 1e-5;
        var ordered = pairs.OrderByDescending(pair => pair.FirstLocalPoint?.Z).ToArray();
        if (ordered.Length is < 1 or > 2 || ordered[0].FirstLocalPoint is not { } high ||
            ordered[^1].SecondLocalPoint is not { } low || !SameAxis(high, low) ||
            !(Math.Abs(high.Z - low.Z - Member.Section.Width) <= tolerance))
            return this;

        if (ordered.Length == 2)
        {
            // The two outer intervals leave exactly the nominal web width between them.
            double sideWidth = (Member.Section.Width - Member.Section.WebThickness) / 2;
            if (ordered[0].SecondLocalPoint is not { } upperWeb || ordered[1].FirstLocalPoint is not { } lowerWeb ||
                !SameAxis(high, upperWeb) || !SameAxis(high, lowerWeb) ||
                !(Math.Abs(high.Z - upperWeb.Z - sideWidth) <= tolerance &&
                  Math.Abs(lowerWeb.Z - low.Z - sideWidth) <= tolerance))
                return this;
        }

        return this with { FirstPoint = high, SecondPoint = low, FullWidthSlot = true };

        static bool SameAxis(ModelVector3D first, ModelVector3D second) =>
            first.X == second.X && first.Y == second.Y;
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
        if (FullWidthSlot)
        {
            double firstHeight = first.Dot(Member.HeightAxis), secondHeight = second.Dot(Member.HeightAxis);
            return Opposite(Member.WidthAxis, -width, width) && firstHeight * secondHeight > 0 &&
                Math.Abs(Math.Abs(firstHeight) - inner) <= faceTolerance &&
                Math.Abs(Math.Abs(secondHeight) - inner) <= faceTolerance;
        }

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
        ModelBoltFrame frame, ModelVector3D point, double tolerance, bool includeNominalPassages = false,
        bool limitSlotToReference = false)
    {
        var origin = Local(RelativeTo(frame.ToModelPoint(point)));
        var direction = Local(frame.AxisZ);
        var section = Member.Section;
        double height = section.Height / 2, width = section.Width / 2;
        double length = RelativeTo(Member.EndCenter).Dot(Member.Axis);
        double web = section.WebThickness / 2, inner = height - section.FlangeThickness, radius = section.RootRadius;
        double filletWidth = web + radius, filletHeight = inner - radius;
        if (includeNominalPassages && FullWidthSlot)
            return IntersectWidthPlanes(frame, point, origin, direction, length, width,
                inner - RoundHeightReach(frame), height, tolerance, ModelBoltPassageSource.ISectionFlangeWidth);

        if (includeNominalPassages && RoundRadius > 0 && radius > 0 &&
            Math.Abs(RelativeTo(frame.ToModelPoint(FirstPoint)).Dot(Member.HeightAxis)) >= filletHeight - tolerance &&
            MatchesNominalWeb(frame, RelativeTo(frame.ToModelPoint(FirstPoint)), RelativeTo(frame.ToModelPoint(SecondPoint)),
                inner, web, tolerance, axisTolerance: 1e-6))
            return IntersectWidthPlanes(frame, point, origin, direction, length, web, 0, WebHeightLimit(frame, inner),
                tolerance, ModelBoltPassageSource.ISectionWebFillet);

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

    private double WebHeightLimit(ModelBoltFrame frame, double inner) =>
        Math.Min(Member.Section.Height / 2, inner + RoundHeightReach(frame));

    private double RoundHeightReach(ModelBoltFrame frame)
    {
        // The center can lie just beyond the web when the projected drill still reaches it.
        var heightAxis = Member.HeightAxis;
        var widthAxis = Member.WidthAxis;
        double slope = frame.AxisZ.Dot(heightAxis) / frame.AxisZ.Dot(widthAxis);
        return RoundRadius * double.Hypot(frame.AxisX.Dot(heightAxis) - slope * frame.AxisX.Dot(widthAxis),
            frame.AxisY.Dot(heightAxis) - slope * frame.AxisY.Dot(widthAxis));
    }

    private IReadOnlyList<BoltFacePassage> IntersectWidthPlanes(ModelBoltFrame frame, ModelVector3D point,
        ModelVector3D origin, ModelVector3D direction, double length, double halfWidth, double minimumHeight,
        double maximumHeight, double tolerance, ModelBoltPassageSource source)
    {
        if (!(Math.Abs(Math.Abs(direction.Y) - 1) <= 1e-6))
            return [];
        double a = (-halfWidth - origin.Y) / direction.Y;
        double b = (halfWidth - origin.Y) / direction.Y;
        double first = Math.Max(a, b), second = Math.Min(a, b);
        if (!IsWithinMember(first) || !IsWithinMember(second))
            return [];

        var normal = Member.WidthAxis;
        return [new(frame.ToModelPoint(point with { Z = first }), frame.ToModelPoint(point with { Z = second }),
            normal, normal, source)];

        bool IsWithinMember(double z)
        {
            double station = origin.X + direction.X * z;
            double height = Math.Abs(origin.Z + direction.Z * z);
            return station > tolerance && station < length - tolerance &&
                height >= minimumHeight - tolerance && height < maximumHeight - tolerance;
        }
    }

    private ModelVector3D RelativeTo(ModelVector3D point) => new(
        point.X - Member.StartCenter.X, point.Y - Member.StartCenter.Y, point.Z - Member.StartCenter.Z);

    private ModelVector3D Local(ModelVector3D vector) =>
        new(vector.Dot(Member.Axis), vector.Dot(Member.WidthAxis), vector.Dot(Member.HeightAxis));
}
