namespace TdbIO.Internal;

internal static class ReinforcementExactSpacing
{
    private const int ExactSpacingMode = 1;
    private const double LengthTolerance = 1e-6;

    internal static IReadOnlyList<ModelVector3D> Resolve(ModelReinforcement reinforcement, TableRow basis)
    {
        if (reinforcement.Distribution is not { SpacingModeCode: ExactSpacingMode } distribution ||
            reinforcement.ReferencePath.Count < 2 || distribution.SpacingValues.Count == 0)
            return [];

        var points = distribution.PlacementPoints;
        if (points.Count < 4)
            return [];
        var first = points[0];
        var last = points[1];
        double span = last.Z - first.Z;
        double transverse = double.Hypot(last.X - first.X, last.Y - first.Y);
        if (!(transverse <= LengthTolerance) || !double.IsFinite(span) || Math.Abs(span) <= LengthTolerance)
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

        var axis = ReinforcementPathReader.TransformVector(basis, new ModelVector3D(0, 0, Math.Sign(span)));
        ModelVector3D origin = reinforcement.ReferencePath[0];
        bool hasLength = false;
        foreach (var point in reinforcement.ReferencePath)
        {
            var delta = new ModelVector3D(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z);
            double length = double.Hypot(double.Hypot(delta.X, delta.Y), delta.Z);
            double axial = delta.X * axis.X + delta.Y * axis.Y + delta.Z * axis.Z;
            if (!double.IsFinite(length) || !(Math.Abs(axial) <= LengthTolerance * Math.Max(1, length))) return [];
            hasLength |= length > LengthTolerance;
        }
        if (!hasLength || distribution.SpacingValues.Count == int.MaxValue) return [];

        var offsets = new ModelVector3D[distribution.SpacingValues.Count + 1];
        double position = initial;
        offsets[0] = Offset(axis, position);
        for (int i = 0; i < distribution.SpacingValues.Count; i++)
        {
            double next = position + distribution.SpacingValues[i];
            if (!(double.IsFinite(next) && next > position)) return [];
            position = next;
            offsets[i + 1] = Offset(axis, position);
        }

        foreach (var point in reinforcement.ReferencePath)
        {
            if (!IsFiniteAfterTranslation(point, offsets[0]) || !IsFiniteAfterTranslation(point, offsets[^1]))
                return [];
        }
        return Array.AsReadOnly(offsets);
    }

    private static ModelVector3D Offset(ModelVector3D axis, double position) =>
        new(axis.X * position, axis.Y * position, axis.Z * position);

    private static bool IsFiniteAfterTranslation(ModelVector3D point, ModelVector3D offset) =>
        double.IsFinite(point.X + offset.X) && double.IsFinite(point.Y + offset.Y) && double.IsFinite(point.Z + offset.Z);
}
