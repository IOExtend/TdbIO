namespace TdbIO.Internal;

internal static class ReinforcementFlexibleSpacing
{
    private const double Tolerance = 0.0001;
    private const double EndRemainderFraction = 0.1;

    internal static ModelReinforcementGroupPlacement? Resolve(ModelReinforcement group, ModelReinforcementFrame frame)
    {
        if (group is not
            {
                ReferencePath: [var start, _, _, _], Hooks: [var firstHook, var lastHook], Splices.Count: 0,
                Distribution: { SpacingModeCode: ReinforcementDistribution.FlexibleEnds,
                    PlacementPoints: [var first, var last, var third, var fourth] } distribution,
            } || firstHook != default || lastHook != default || third != default || fourth != default ||
            Math.Abs(last.X - first.X) > Tolerance || Math.Abs(last.Y - first.Y) > Tolerance)
            return null;

        var spacing = distribution.SpacingValues;
        if (spacing.Count == 0 || !(spacing[0] > 0) || spacing.Skip(1).Any(value => value != spacing[0]))
            return null;

        double step = spacing[0];
        double difference = last.Z - first.Z;
        double span = Math.Abs(difference);
        double wholeSteps = Math.Floor(span / step);
        if (!(span > Tolerance && wholeSteps < int.MaxValue - 2) || spacing.Count > 1 && spacing.Count != wholeSteps)
            return null;

        var z = frame.AxisZ;
        foreach (var point in group.ReferencePath)
        {
            double fromStart = (point.X - start.X) * z.X + (point.Y - start.Y) * z.Y + (point.Z - start.Z) * z.Z;
            if (!(Math.Abs(fromStart) <= Tolerance)) return null;
        }

        // The outer bars use the placement planes. The inner positions form a centred lattice.
        var frameFromStart = new ModelVector3D(frame.Origin.X - start.X, frame.Origin.Y - start.Y, frame.Origin.Z - start.Z);
        double offset = frameFromStart.Dot(z) + first.Z;
        double remainder = span - wholeSteps * step;
        int interiorCount = (int)wholeSteps;
        if (remainder < EndRemainderFraction * step) interiorCount--;

        int count = interiorCount + 2;
        var firstOffset = Along(offset);
        var lastOffset = count == 1 ? firstOffset : Along(offset + difference);

        foreach (var point in group.ReferencePath)
        {
            if (!FiniteAt(point, firstOffset) || !FiniteAt(point, lastOffset)) return null;
        }
        double direction = Math.Sign(difference);
        double margin = interiorCount > 0 ? (span - (interiorCount - 1) * step) / 2 : 0;
        return new ModelReinforcementGroupPlacement(count, firstOffset,
            Along(offset + direction * margin), Along(direction * step), lastOffset);

        ModelVector3D Along(double value) => new(z.X * value, z.Y * value, z.Z * value);
    }

    private static bool FiniteAt(ModelVector3D point, ModelVector3D offset) =>
        double.IsFinite(point.X + offset.X) && double.IsFinite(point.Y + offset.Y) && double.IsFinite(point.Z + offset.Z);
}
