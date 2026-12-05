namespace TdbIO.Internal;

internal sealed record ISectionBoltReference(ModelISectionMemberGeometry Member,
    ModelVector3D FirstPoint, ModelVector3D SecondPoint)
{
    internal static ISectionBoltReference? Read(ModelBoltPenetration passage, ProfileCatalogDocument catalog)
    {
        if (passage.FirstLocalPoint is not { } first || passage.SecondLocalPoint is not { } second ||
            passage.First.Part is not { IsCuttingOperand: false } part ||
            part.ResolveISectionMemberGeometry(catalog) is not { } member)
            return null;

        return new(member, first, second);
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
        if (Opposite(Member.WidthAxis, -web, web) && Within(Member.HeightAxis, -filletHeight, filletHeight))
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
        ModelBoltFrame frame, ModelVector3D point, double tolerance)
    {
        var origin = Local(RelativeTo(frame.ToModelPoint(point)));
        var direction = Local(frame.AxisZ);
        var section = Member.Section;
        double height = section.Height / 2, width = section.Width / 2;
        double length = RelativeTo(Member.EndCenter).Dot(Member.Axis);
        if (StraightSectionBoltIntersection.Clip(origin, direction, new(0, -width, -height), new(length, width, height), tolerance)
            is not { } cut)
            return [];

        double web = section.WebThickness / 2, inner = height - section.FlangeThickness, radius = section.RootRadius;
        double filletWidth = web + radius, filletHeight = inner - radius;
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
        return cut.GetSegments(frame, point, Member.Axis, Member.WidthAxis, Member.HeightAxis, (w, h) =>
        {
            double u = Math.Abs(w), v = Math.Abs(h);
            return u < web - tolerance || v > inner + tolerance ||
                u < filletWidth && v > filletHeight && double.Hypot(filletWidth - u, v - filletHeight) > radius + tolerance;
        });
    }

    private ModelVector3D RelativeTo(ModelVector3D point) => new(
        point.X - Member.StartCenter.X, point.Y - Member.StartCenter.Y, point.Z - Member.StartCenter.Z);

    private ModelVector3D Local(ModelVector3D vector) =>
        new(vector.Dot(Member.Axis), vector.Dot(Member.WidthAxis), vector.Dot(Member.HeightAxis));
}
