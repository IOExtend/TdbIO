namespace TdbIO.Internal;

internal static class ReinforcementExactSpacing
{
    private const double LengthTolerance = 1e-6;

    internal static IReadOnlyList<ModelVector3D> Resolve(ModelReinforcement reinforcement, TableRow basis, bool omitFirst = false)
    {
        if (reinforcement.Distribution is not { SpacingModeCode: ReinforcementDistribution.ByExactSpacing } distribution ||
            reinforcement.ReferencePath.Count < 2 || distribution.SpacingValues.Count == 0)
            return [];

        var points = distribution.PlacementPoints;
        if (points.Count < 4)
            return [];
        var first = points[0];
        var last = points[1];
        double span = last.Z - first.Z;
        double transverse = double.Hypot(last.X - first.X, last.Y - first.Y);
        bool polyline = SupportsPolyline(reinforcement);
        if ((!polyline && !(transverse <= LengthTolerance)) || !double.IsFinite(span) || Math.Abs(span) <= LengthTolerance)
            return [];

        double initial;
        if (points is [_, _, var third, var fourth] && third == fourth && third is { X: 0, Y: 0, Z: >= 0 })
        {
            // An equal axial value in both placement slots shifts the first explicit station.
            initial = third.Z;
        }
        else if (reinforcement.ReferencePath.Count == 5 && points.Count == 7)
        {
            // These extra tuples carry in-plane shaping values. An axial value would need a different layout.
            for (int i = 2; i < points.Count; i++)
                if (points[i].Z != 0) return [];
            initial = 0;
        }
        else
        {
            return [];
        }

        double sign = Math.Sign(span);
        var axis = ReinforcementPathReader.TransformVector(basis, new ModelVector3D(0, 0, sign));
        ModelVector3D startOffset = default;
        if (polyline)
        {
            if (transverse > LengthTolerance)
            {
                var spread = ReinforcementPathReader.TransformVector(basis, new(last.X - first.X, last.Y - first.Y, span));
                if (spread.Unit() is not { } direction) return [];
                axis = direction;
            }
            // The stored elevation remains on the reference Z axis even when the interval direction is skewed.
            startOffset = ReinforcementPathReader.TransformVector(basis, new ModelVector3D(0, 0, first.Z));
        }
        ModelVector3D origin = reinforcement.ReferencePath[0];
        bool hasLength = false;
        foreach (var point in reinforcement.ReferencePath)
        {
            var delta = new ModelVector3D(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z);
            double length = double.Hypot(double.Hypot(delta.X, delta.Y), delta.Z);
            double axial = delta.X * axis.X + delta.Y * axis.Y + delta.Z * axis.Z;
            if (!double.IsFinite(length) || !polyline && !(Math.Abs(axial) <= LengthTolerance * Math.Max(1, length)))
                return [];
            hasLength |= length > LengthTolerance;
        }
        return hasLength ? BuildOffsets(distribution.SpacingValues, axis, startOffset, initial,
            reinforcement.ReferencePath, omitFirst) : [];
    }

    internal static IReadOnlyList<ModelVector3D> BuildOffsets(IReadOnlyList<double> intervals, ModelVector3D axis,
        ModelVector3D startOffset, double initial, IReadOnlyList<ModelVector3D> path, bool omitFirst = false)
    {
        if (intervals.Count is 0 or int.MaxValue || !double.IsFinite(initial)) return [];
        int firstIntervalIndex = omitFirst ? 0 : 1;
        var offsets = new ModelVector3D[intervals.Count + firstIntervalIndex];
        double position = initial;
        if (!omitFirst) offsets[0] = At(position);
        for (int i = 0; i < intervals.Count; i++)
        {
            double next = position + intervals[i];
            if (!(double.IsFinite(next) && next > position)) return [];
            position = next;
            offsets[i + firstIntervalIndex] = At(position);
        }

        foreach (var point in path)
        {
            if (!IsFiniteAfterTranslation(point, offsets[0]) || !IsFiniteAfterTranslation(point, offsets[^1]))
                return [];
        }
        return Array.AsReadOnly(offsets);

        ModelVector3D At(double distance)
        {
            var offset = Offset(axis, distance);
            return startOffset == default ? offset : new(startOffset.X + offset.X, startOffset.Y + offset.Y, startOffset.Z + offset.Z);
        }
    }

    internal static bool SupportsPolyline(ModelReinforcement reinforcement) => reinforcement is
    {
        ReferencePath.Count: 6 or 8,
        Distribution.SpacingModeCode: ReinforcementDistribution.ByExactSpacing,
        Hooks: [var firstHook, var lastHook],
        BendRadii: [> 0],
        Splices.Count: 0,
    } && firstHook == default && lastHook == default;

    private static ModelVector3D Offset(ModelVector3D axis, double position) =>
        new(axis.X * position, axis.Y * position, axis.Z * position);

    private static bool IsFiniteAfterTranslation(ModelVector3D point, ModelVector3D offset) =>
        double.IsFinite(point.X + offset.X) && double.IsFinite(point.Y + offset.Y) && double.IsFinite(point.Z + offset.Z);
}
