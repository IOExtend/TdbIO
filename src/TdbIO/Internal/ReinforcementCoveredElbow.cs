namespace TdbIO.Internal;

internal sealed record ReinforcementCoveredElbow(ModelVector3D Start, ModelVector3D Corner, ModelVector3D End)
{
    internal static (ReinforcementCoveredElbow Shape, ModelReinforcementGroupPlacement Placement,
        IReadOnlyList<ModelVector3D> ExactOffsets)? Read(
        ModelReinforcement bar, TableRow basis)
    {
        if (bar is not
            {
                ReferencePath: [var start, var corner, var end],
                Hooks: [var firstHook, var lastHook],
                Splices.Count: 0,
                Distribution:
                {
                    SpacingModeCode: ReinforcementDistribution.ByExactSpacing or 3,
                    PlacementPoints: [var first, var last, var firstCover, var lastCover, var endCover],
                } distribution,
            } || firstHook != default || lastHook != default || firstCover.Z < 0 ||
            firstCover.Z != lastCover.Z || firstCover.Z != endCover.Z ||
            Shape(start, corner, end, firstCover, lastCover, endCover) is not { } shaped)
            return null;
        var (shape, normal) = shaped;
        var (a, b, c) = shape;

        var spread = ReinforcementPathReader.TransformVector(basis, Difference(last, first));
        double length = double.Hypot(double.Hypot(spread.X, spread.Y), spread.Z);
        double span = length - 2 * firstCover.Z;
        if (spread.Unit() is not { } direction || !(Math.Abs(direction.Dot(normal)) > 1e-6))
            return null;

        if (distribution.SpacingModeCode == ReinforcementDistribution.ByExactSpacing)
        {
            var offsets = ReinforcementExactSpacing.BuildOffsets(distribution.SpacingValues, direction, default,
                firstCover.Z, [a, b, c]);
            return offsets.Count > 0 ? (shape, new(offsets), offsets) : null;
        }

        if (distribution.SpacingValues is not [var target] ||
            ReinforcementTargetSpacing.GetBarCount(span, target) is not int count)
            return null;

        double step = count == 1 ? 0 : span / (count - 1);
        var firstOffset = Along(firstCover.Z);
        var lastOffset = count == 1 ? firstOffset : Along(length - firstCover.Z);
        if (!FiniteAt(a, firstOffset) || !FiniteAt(b, firstOffset) || !FiniteAt(c, firstOffset) ||
            !FiniteAt(a, lastOffset) || !FiniteAt(b, lastOffset) || !FiniteAt(c, lastOffset))
            return null;

        return (shape, new(count, firstOffset, Along(firstCover.Z + step), Along(step), lastOffset), []);

        ModelVector3D Along(double distance) => new(direction.X * distance, direction.Y * distance, direction.Z * distance);
    }

    internal static ReinforcementCoveredElbow? ReadSingle(IReadOnlyList<ModelVector3D> path,
        IReadOnlyList<ModelVector3D> placement, ModelVector3D axisZ)
    {
        if (path is not [var start, var corner, var end] ||
            placement is not [var first, var last, var firstCover, var lastCover, var endCover] ||
            first != default || last != default || firstCover.Z < 0 || firstCover.Z != lastCover.Z || endCover.Z != 0 ||
            Shape(start, corner, end, firstCover, lastCover, endCover) is not { } shaped ||
            shaped.Normal.Dot(axisZ) < 1 - 1e-6)
            return null;

        return new(Shift(shaped.Shape.Start), Shift(shaped.Shape.Corner), Shift(shaped.Shape.End));

        ModelVector3D Shift(ModelVector3D point) =>
            new(point.X - axisZ.X * firstCover.Z, point.Y - axisZ.Y * firstCover.Z, point.Z - axisZ.Z * firstCover.Z);
    }

    private static (ReinforcementCoveredElbow Shape, ModelVector3D Normal)? Shape(ModelVector3D start,
        ModelVector3D corner, ModelVector3D end, ModelVector3D firstCover, ModelVector3D lastCover, ModelVector3D endCover)
    {
        if (firstCover.X < 0 || lastCover.X < 0 || firstCover.X != firstCover.Y || lastCover.X != lastCover.Y ||
            endCover.X < 0 || endCover.Y < 0 || Difference(corner, start).Unit() is not { } incoming ||
            Difference(end, corner).Unit() is not { } outgoing)
            return null;
        var turn = incoming.Cross(outgoing);
        if (!(turn.Dot(turn) > 1e-12) || turn.Unit() is not { } normal)
            return null;

        var normalAtStart = normal.Cross(incoming);
        var normalAtEnd = normal.Cross(outgoing);
        var a = ReinforcementBendPath.OffsetCorner(start, normalAtStart, incoming, firstCover.X, endCover.X);
        var b = ReinforcementBendPath.OffsetCorner(corner, normalAtStart, normalAtEnd, firstCover.X, lastCover.X);
        var c = ReinforcementBendPath.OffsetCorner(end, normalAtEnd, outgoing, lastCover.X, -endCover.Y);
        return Difference(b, a).Dot(incoming) > 1e-6 && Difference(c, b).Dot(outgoing) > 1e-6
            ? (new(a, b, c), normal) : null;
    }

    private static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static bool FiniteAt(ModelVector3D p, ModelVector3D offset) =>
        double.IsFinite(p.X + offset.X) && double.IsFinite(p.Y + offset.Y) && double.IsFinite(p.Z + offset.Z);
}
