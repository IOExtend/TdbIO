namespace TdbIO.Internal;

internal sealed record ReinforcementStirrup(ModelVector3D PlaneNormal, IReadOnlyList<ModelVector3D> Corners,
    double SideCover, (double First, double Last)? HookClearance, bool ExcludesOuterBars,
    (ModelVector3D Start, ModelVector3D End)? Overlap = null)
{
    private const double Tolerance = 0.0001;

    internal static ReinforcementStirrup? Read(ModelReinforcement bar, ModelReinforcementFrame frame, int family)
    {
        if (bar is not
            {
                ReferencePath: [var start, _, _, _, var corner, ..],
                Hooks: [{ InnerRadius: > 0, StraightLength: > 0 } first, { InnerRadius: > 0, StraightLength: > 0 } last],
                Splices.Count: 0,
                Distribution:
                {
                    SpacingModeCode: ReinforcementDistribution.FlexibleEnds or ReinforcementDistribution.ByExactSpacing,
                } distribution,
            } || !Near(start, corner))
            return null;

        var points = distribution.PlacementPoints;
        bool exact = distribution.SpacingModeCode == ReinforcementDistribution.ByExactSpacing;
        bool hasNoCover = exact && points is [_, _, var third, var fourth] && third == default && fourth == default;
        bool overlaps = !exact && family == 1 && bar.ReferencePath.Count == 6 && first.AngleDegrees == 135 &&
            last.AngleDegrees == 135;
        bool rectangular = bar.ReferencePath.Count == 5 && first.AngleDegrees == last.AngleDegrees &&
            (first.AngleDegrees == 90 || hasNoCover && first.AngleDegrees == 135);
        int expectedPoints = overlaps || hasNoCover ? 4 : !exact && family == 1 ? 8 : 7;
        if (family is not (1 or 4) || exact && family != 1 || !(overlaps || rectangular) ||
            points.Count != expectedPoints)
            return null;

        double sideCover = points[2].Z;
        if (sideCover < 0 || points.Skip(2).Any(point => point.Z != sideCover)) return null;

        var cover = new double[4];
        var directions = new ModelVector3D[4];
        var normals = new ModelVector3D[4];
        for (int i = 0; i < 4; i++)
        {
            // The overlapping shape stores one common cover. Rectangles store one per leg.
            var value = hasNoCover ? default : points[overlaps ? 2 : i + 2];
            if (value.X != value.Y || value.X < 0 ||
                Difference(bar.ReferencePath[i + 1], bar.ReferencePath[i]).Unit() is not { } axis ||
                Math.Abs(axis.Dot(frame.AxisZ)) > 1e-6)
                return null;
            cover[i] = value.X;
            directions[i] = axis;
            normals[i] = frame.AxisZ.Cross(axis);
        }

        var endCover = points[^1];
        if (endCover.X < 0 || endCover.Y < 0 || family == 4 && (endCover.X != endCover.Y || sideCover != 0) ||
            !exact && rectangular && family == 1 && (points[6].X != cover[0] || points[6].Y != cover[0]))
            return null;

        var corners = new ModelVector3D[4];
        for (int i = 0; i < 4; i++)
        {
            int previous = (i + 3) % 4;
            double turn = directions[previous].Cross(directions[i]).Dot(frame.AxisZ);
            if (!(turn >= (overlaps ? 1e-6 : 1 - 1e-6))) return null;
            corners[i] = ReinforcementBendPath.OffsetCorner(bar.ReferencePath[i], normals[previous], normals[i],
                cover[previous], cover[i]);
            if (Difference(corners[i], bar.ReferencePath[i]).Dot(frame.AxisZ) is not (>= -Tolerance and <= Tolerance))
                return null;
        }

        (ModelVector3D Start, ModelVector3D End)? overlap = null;
        if (overlaps)
        {
            var end = bar.ReferencePath[5];
            var overlapVector = Difference(end, corner);
            if (overlapVector.Unit() is not { } axis || axis.Dot(directions[0]) < 1 - 1e-8 ||
                Math.Abs(axis.Dot(frame.AxisZ)) > 1e-6 || overlapVector.Dot(axis) <= 2 * cover[0] ||
                Difference(bar.ReferencePath[1], start).Dot(directions[0]) <= overlapVector.Dot(axis))
                return null;
            var endNormal = frame.AxisZ.Cross(axis);
            corners[0] = ReinforcementBendPath.OffsetCorner(corner, normals[3], endNormal, cover[3], cover[0]);
            overlap = (ReinforcementBendPath.OffsetCorner(start, normals[0], directions[0], cover[0], cover[0]),
                ReinforcementBendPath.OffsetCorner(end, endNormal, new(-axis.X, -axis.Y, -axis.Z), cover[0], cover[0]));
        }

        return new(frame.AxisZ, corners, sideCover, hasNoCover ? null : (cover[^1] - endCover.X, cover[0] - endCover.Y),
            family == 4, overlap);
    }

    private static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static bool Near(ModelVector3D a, ModelVector3D b) =>
        double.Hypot(double.Hypot(a.X - b.X, a.Y - b.Y), a.Z - b.Z) <= Tolerance;
}
