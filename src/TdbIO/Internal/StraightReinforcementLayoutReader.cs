namespace TdbIO.Internal;

internal readonly record struct StraightReinforcementLayout(ModelVector3D AxisX, ModelVector3D AxisZ, int BarCount,
    ModelStraightReinforcementAxis First, ModelStraightReinforcementAxis Last);

internal static class StraightReinforcementLayoutReader
{
    private const double Tolerance = 0.0001;

    internal static StraightReinforcementLayout? ReadVariable(ModelReinforcement group, ModelReinforcementFrame frame,
        TableRow definition, TableRow attribute, TableRow settings)
    {
        ReadOnlySpan<byte> flags = settings.Body.Span;
        var body = definition.Body.Span;
        if (group is not
            {
                ReferencePath: [var firstStart, var firstEnd, var lastStart, var lastEnd],
                Distribution: { SpacingModeCode: 3, PlacementPoints: [var first, var last, var third, var fourth] } distribution,
                Hooks: [var firstHook, var lastHook],
            } || firstHook != default || lastHook != default || third != default || fourth != default ||
            body[8..16].IndexOfAnyExcept((byte)0) >= 0 || body[32..].IndexOfAnyExcept((byte)0) >= 0 ||
            Bytes.I32(attribute.Body.Span, ReinforcementPathReader.AttributeTailOffset) != 0 ||
            Bytes.I32(flags, 4) != 0 || Bytes.I32(flags, 8) != 7 || Bytes.I32(flags, 16) != 0 ||
            Bytes.I32(flags, 28) != 1 || flags[32..40].IndexOfAnyExcept((byte)0) >= 0 ||
            Bytes.I32(flags, 40) != 1 || Bytes.I32(flags, 44) != 2 || flags[48..].IndexOfAnyExcept((byte)0) >= 0)
            return null;

        double span = first.Z - last.Z;
        if (!(span > Tolerance && double.IsFinite(span)) ||
            Math.Abs(last.X - first.X) > Tolerance || Math.Abs(last.Y - first.Y) > Tolerance ||
            Math.Abs(frame.AxisX.Dot(frame.AxisY)) > 1e-6 ||
            !AlongBarAxis(firstStart, firstEnd, frame.AxisX) || !AlongBarAxis(lastStart, lastEnd, frame.AxisX) ||
            !OnLastStation(firstStart, lastStart) || !OnLastStation(firstStart, lastEnd) ||
            GetBarCount(distribution.SpacingValues, span) is not int count)
            return null;

        return new(frame.AxisX, frame.AxisZ, count, new(firstStart, firstEnd), new(lastStart, lastEnd));

        bool OnLastStation(ModelVector3D start, ModelVector3D end)
        {
            var delta = Difference(end, start);
            return Math.Abs(delta.Dot(frame.AxisZ) + span) <= Tolerance && Math.Abs(delta.Dot(frame.AxisY)) <= Tolerance;
        }
    }

    internal static StraightReinforcementLayout? ReadSplicedUniform(ModelReinforcement group, ModelReinforcementFrame frame)
    {
        if (group is not
            {
                ReferencePath: [var start, var end],
                Distribution: { PlacementPoints: [var first, var last, var third, var fourth] } distribution,
                Hooks: [var firstHook, var lastHook],
            } || firstHook != default || lastHook != default || third != default || fourth != default ||
            Math.Abs(frame.AxisX.Dot(frame.AxisY)) > 1e-6 || !AlongBarAxis(start, end, frame.AxisX))
            return null;

        var axis = new ModelStraightReinforcementAxis(start, end);
        if (distribution.SpacingModeCode == ReinforcementDistribution.ByBarCount &&
            distribution.SpacingValues is [1])
            return new(frame.AxisX, frame.AxisZ, 1, axis, axis);

        var delta = Difference(last, first);
        if (distribution.SpacingModeCode != 3 || distribution.SpacingValues.Count != 1 ||
            !(delta.Z < -Tolerance) || Math.Abs(delta.Y) > Tolerance ||
            GetBarCount(distribution.SpacingValues, double.Hypot(delta.X, delta.Z)) is not int count)
            return null;

        var translation = Offset(default, frame.AxisX, frame.AxisZ, delta.X, delta.Z);
        var lastAxis = new ModelStraightReinforcementAxis(Add(start, translation), Add(end, translation));
        return AlongBarAxis(lastAxis.Start, lastAxis.End, frame.AxisX)
            ? new(frame.AxisX, frame.AxisZ, count, axis, lastAxis) : null;
    }

    private static int? GetBarCount(IReadOnlyList<double> spacing, double span)
    {
        if (spacing.Count == 0 || !(spacing[0] > 0) || spacing.Skip(1).Any(value => value != 0))
            return null;
        double target = spacing[0], ratio = span / target;
        if (!(ratio > 0 && ratio < int.MaxValue - 1)) return null;
        int lower = Math.Max(1, (int)Math.Floor(ratio));
        int upper = Math.Max(1, (int)Math.Ceiling(ratio));
        int nearestIntervals = Math.Max(1, (int)Math.Round(ratio, MidpointRounding.AwayFromZero));
        double lowerError = Math.Abs(span / lower - target);
        double upperError = Math.Abs(span / upper - target);
        int closestSpacing = lowerError <= upperError ? lower : upper;
        // The compared layouts do not distinguish rounding intervals from minimizing the spacing error.
        if (lower != upper && (closestSpacing != nearestIntervals || Math.Abs(ratio - lower - 0.5) <= 1e-12 ||
            Math.Abs(lowerError - upperError) <= 1e-9))
            return null;
        if (spacing.Count > 1 && spacing.Count != closestSpacing && spacing.Count != closestSpacing + 1)
            return null;
        return closestSpacing + 1;
    }

    internal static StraightReinforcementLayout? Resolve(ModelReinforcement group, double diameter)
    {
        if (group is not { StraightLayout: { } layout, StoredPlaneOperationCount: 0 })
            return null;
        if (group.Splices.Count == 0) return layout;

        double startLap = 0, endLap = 0;
        bool shifted = false;
        var visited = new HashSet<ModelReinforcement>();
        var current = group;
        while (visited.Add(current))
        {
            if (!ReadSplices(current, out var incoming, out var outgoing)) return null;
            if (current == group)
            {
                startLap = incoming?.StoredSplice?.LapLength / 2 ?? 0;
                endLap = outgoing?.StoredSplice?.LapLength / 2 ?? 0;
            }
            if (incoming is null)
            {
                var first = Shift(layout.First);
                var last = Shift(layout.Last);
                return AlongBarAxis(first.Start, first.End, layout.AxisX) && AlongBarAxis(last.Start, last.End, layout.AxisX)
                    ? layout with { First = first, Last = last } : null;
            }

            current = incoming.FirstReinforcement!;
            shifted = !shifted;
        }
        return null;

        ModelStraightReinforcementAxis Shift(ModelStraightReinforcementAxis axis)
        {
            double lateral = shifted ? -diameter : 0;
            return new(Offset(axis.Start, layout.AxisX, layout.AxisZ, -startLap, lateral),
                Offset(axis.End, layout.AxisX, layout.AxisZ, endLap, lateral));
        }
    }

    private static bool ReadSplices(ModelReinforcement group, out ModelReinforcementSplice? incoming,
        out ModelReinforcementSplice? outgoing)
    {
        incoming = outgoing = null;
        foreach (var splice in group.Splices)
        {
            if (splice is not
                {
                    StoredSplice: { SpliceTypeCode: 2, LapLength: > 0 and < double.PositiveInfinity,
                        Field12: 0, Field16: 1, Field32: 0, Field40: 0, Field48: 1 },
                    FirstReinforcement: { StraightLayout: { } left, StoredPlaneOperationCount: 0 } first,
                    SecondReinforcement: { StraightLayout: { } right, StoredPlaneOperationCount: 0 } second,
                } || first == second || first.Grade != second.Grade || first.Size != second.Size ||
                left.BarCount != right.BarCount || !Near(left.AxisX, right.AxisX) || !Near(left.AxisZ, right.AxisZ) ||
                !Near(left.First.End, right.First.Start) || !Near(left.Last.End, right.Last.Start))
                return false;
            if (group == first && outgoing is null) outgoing = splice;
            else if (group == second && incoming is null) incoming = splice;
            else return false;
        }
        return true;
    }

    private static bool AlongBarAxis(ModelVector3D start, ModelVector3D end, ModelVector3D axis)
    {
        var delta = Difference(end, start);
        double length = delta.Dot(axis);
        return length > Tolerance && double.IsFinite(length) && Near(delta, new(axis.X * length, axis.Y * length, axis.Z * length));
    }

    private static bool Near(ModelVector3D a, ModelVector3D b) =>
        double.Hypot(double.Hypot(a.X - b.X, a.Y - b.Y), a.Z - b.Z) <= Tolerance;

    private static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static ModelVector3D Add(ModelVector3D a, ModelVector3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    private static ModelVector3D Offset(ModelVector3D point, ModelVector3D axisX, ModelVector3D axisZ, double axial, double lateral) =>
        new(point.X + axial * axisX.X + lateral * axisZ.X,
            point.Y + axial * axisX.Y + lateral * axisZ.Y,
            point.Z + axial * axisX.Z + lateral * axisZ.Z);
}
