namespace TdbIO.Internal;

internal sealed record ReinforcementCoveredStirrup(ModelVector3D PlaneNormal, IReadOnlyList<ModelVector3D> Corners,
    double SideCover, double FirstHookClearance, double LastHookClearance, bool ExcludesOuterBars)
{
    private const double Tolerance = 0.0001;

    internal static ReinforcementCoveredStirrup? Read(ModelReinforcement bar, ModelReinforcementFrame frame, int family)
    {
        if (bar is not
            {
                ReferencePath: [var start, _, _, _, var end],
                Hooks: [{ AngleDegrees: 90, InnerRadius: > 0, StraightLength: > 0 },
                    { AngleDegrees: 90, InnerRadius: > 0, StraightLength: > 0 }],
                Distribution: { SpacingModeCode: ReinforcementDistribution.FlexibleEnds } distribution,
            } || !Near(start, end))
            return null;

        var points = distribution.PlacementPoints;
        if (family == 1 && points.Count != 8 || family == 4 && points.Count != 7 || family is not (1 or 4))
            return null;

        double sideCover = points[2].Z;
        if (sideCover < 0 || points.Skip(2).Any(point => point.Z != sideCover)) return null;

        // Four consecutive triples hold centreline offsets for the four legs.
        var cover = new double[4];
        var directions = new ModelVector3D[4];
        var normals = new ModelVector3D[4];
        for (int i = 0; i < 4; i++)
        {
            var value = points[i + 2];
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
            family == 1 && (points[6].X != cover[0] || points[6].Y != cover[0]))
            return null;

        var corners = new ModelVector3D[4];
        for (int i = 0; i < 4; i++)
        {
            int previous = (i + 3) % 4;
            if (directions[previous].Cross(directions[i]).Dot(frame.AxisZ) < 1 - 1e-6) return null;
            double dot = normals[previous].Dot(normals[i]);
            double divisor = 1 - dot * dot;
            double alongPrevious = (cover[previous] - cover[i] * dot) / divisor;
            double alongCurrent = (cover[i] - cover[previous] * dot) / divisor;
            var point = bar.ReferencePath[i];
            var a = normals[previous];
            var b = normals[i];
            corners[i] = new(point.X + a.X * alongPrevious + b.X * alongCurrent,
                point.Y + a.Y * alongPrevious + b.Y * alongCurrent,
                point.Z + a.Z * alongPrevious + b.Z * alongCurrent);
            if (Difference(corners[i], point).Dot(frame.AxisZ) is not (>= -Tolerance and <= Tolerance)) return null;
        }

        return new(frame.AxisZ, corners, sideCover, cover[^1] - endCover.X, cover[0] - endCover.Y, family == 4);
    }

    private static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static bool Near(ModelVector3D a, ModelVector3D b) =>
        double.Hypot(double.Hypot(a.X - b.X, a.Y - b.Y), a.Z - b.Z) <= Tolerance;
}
