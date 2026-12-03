namespace TdbIO.Internal;

internal readonly record struct VariableReinforcementLayout(ModelVector3D AxisX, ModelVector3D AxisZ, int BarCount);

internal static class VariableReinforcementReader
{
    private const double Tolerance = 0.0001;

    internal static VariableReinforcementLayout? ReadLayout(ModelReinforcement group, ModelReinforcementFrame frame,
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

        return new(frame.AxisX, frame.AxisZ, count);

        bool OnLastStation(ModelVector3D start, ModelVector3D end)
        {
            var delta = Difference(end, start);
            return Math.Abs(delta.Dot(frame.AxisZ) + span) <= Tolerance && Math.Abs(delta.Dot(frame.AxisY)) <= Tolerance;
        }
    }

    private static int? GetBarCount(IReadOnlyList<double> spacing, double span)
    {
        if (spacing.Count == 0 || !(spacing[0] > 0) || spacing.Skip(1).Any(value => value != 0))
            return null;
        double target = spacing[0], ratio = span / target;
        if (!(ratio < int.MaxValue - 1)) return null;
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

    internal static ModelVariableReinforcementGeometry? Resolve(ModelReinforcement group, ReinforcementCatalog? catalog)
    {
        if (catalog is null || group is not
            {
                VariableLayout: { } layout, Grade: { } grade, Size: { } size,
                ReferencePath: [var firstStart, var firstEnd, var lastStart, var lastEnd],
                StoredPlaneOperationCount: 0,
            } || !catalog.TryGetActualDiameter(grade, size, out double diameter))
            return null;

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
                ModelStraightReinforcementAxis first = Shift(firstStart, firstEnd);
                ModelStraightReinforcementAxis last = Shift(lastStart, lastEnd);
                return AlongBarAxis(first.Start, first.End, layout.AxisX) && AlongBarAxis(last.Start, last.End, layout.AxisX)
                    ? new(grade, size, diameter, layout.BarCount, first, last) : null;
            }

            ModelReinforcement previous = incoming.FirstReinforcement!;
            if (previous is not { VariableLayout: { } previousLayout, StoredPlaneOperationCount: 0 } ||
                current.VariableLayout is not { } currentLayout ||
                previousLayout.BarCount != currentLayout.BarCount ||
                !Near(previousLayout.AxisX, currentLayout.AxisX) || !Near(previousLayout.AxisZ, currentLayout.AxisZ))
                return null;

            current = previous;
            shifted = !shifted;
        }
        return null;

        ModelStraightReinforcementAxis Shift(ModelVector3D start, ModelVector3D end)
        {
            double lateral = shifted ? -diameter : 0;
            return new(Offset(start, layout, -startLap, lateral), Offset(end, layout, endLap, lateral));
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
                    FirstReinforcement: { } first,
                    SecondReinforcement: { } second,
                } || first == second || first.Grade != second.Grade || first.Size != second.Size ||
                first.ReferencePath is not [_, var endOfFirst, _, var lastEndOfFirst] ||
                second.ReferencePath.Count is not (2 or 4) || !Near(endOfFirst, second.ReferencePath[0]))
                return false;
            if (second.ReferencePath.Count == 4 && !Near(lastEndOfFirst, second.ReferencePath[2])) return false;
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

    private static ModelVector3D Offset(ModelVector3D point, VariableReinforcementLayout layout, double axial, double lateral) =>
        new(point.X + axial * layout.AxisX.X + lateral * layout.AxisZ.X,
            point.Y + axial * layout.AxisX.Y + lateral * layout.AxisZ.Y,
            point.Z + axial * layout.AxisX.Z + lateral * layout.AxisZ.Z);
}
