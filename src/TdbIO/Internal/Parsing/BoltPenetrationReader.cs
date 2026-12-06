namespace TdbIO.Internal;

internal static class BoltPenetrationReader
{
    public static IReadOnlyList<ModelBoltPenetration> Read(IReadOnlyList<ModelBoltHole> holes,
        IReadOnlyList<ModelBoltHoleSpan> spans, ModelBoltPointList? pointList, IReadOnlyList<ModelBoltHoleSetting> settings)
    {
        if (spans.Count != 1 || spans[0].HoleRecordCount != holes.Count || holes.Count < 2)
            return [];

        var ordered = holes.OrderBy(hole => hole.No).ToArray();
        var span = spans[0];
        double minZ = ordered.Min(hole => hole.PointZ), maxZ = ordered.Max(hole => hole.PointZ);
        ModelVector3D? referencePoint = pointList?.Points is { Count: > 0 } points &&
            points[0].Position is { Z: 0 } firstPoint && MatchesReferencePoint(firstPoint, span.First) &&
            MatchesReferencePoint(firstPoint, span.Second) && span.First.Z == minZ && span.Second.Z == maxZ
            ? firstPoint : null;

        int pairCount = ordered.Length / 2;
        int pairedBoundaries = pairCount * 2;
        double? extendedExitZ = null;
        if (ordered.Length != pairedBoundaries)
        {
            var end = ordered[^1];
            var previous = ordered[^2];
            // The additional boundary has no length and follows the last BPL pair in hole-number order.
            if (referencePoint is null || pairCount > settings.Count ||
                settings[pairCount - 1] is not { IsSelected: true, Definition: { } definition } ||
                !definition.TryGetCenteredSlot(out _, out _) ||
                end is not { Part.BentPlateGeometry: not null, Length: 0, LongHoleType: 0, LongHoleDir: 0, ShorteningLength: 0 } ||
                end.No != ordered.Length || end.PartId != previous.PartId || end.PointZ != minZ ||
                !double.IsFinite(end.PointZ) || !(end.PointZ < previous.PointZ))
                return [];
            extendedExitZ = end.PointZ;
        }

        var penetrations = new ModelBoltPenetration[pairCount];
        for (int i = 0; i < pairedBoundaries; i += 2)
        {
            var first = ordered[i];
            var second = ordered[i + 1];
            if (first.No != i + 1 || second.No != i + 2 || first.PartId != second.PartId || first.PartId <= 0)
                return [];

            double spanLength = first.PointZ - second.PointZ;
            if (!double.IsFinite(spanLength))
                return [];
            // An ascending pair writes its negative length on the lower point.
            if (spanLength < 0 && first.Length == spanLength && second.Length == 0)
                (first, second) = (second, first);
            else if (!(spanLength > 0 && spanLength == -second.Length))
                return [];

            var penetration = new ModelBoltPenetration(first, second);
            if (referencePoint is { } point)
                penetration = penetration with
                {
                    FirstLocalPoint = point with { Z = first.PointZ },
                    SecondLocalPoint = point with { Z = second.PointZ },
                    ExtendedExitZ = i + 2 == pairedBoundaries ? extendedExitZ : null,
                };
            penetrations[i / 2] = penetration;
        }
        return Array.AsReadOnly(penetrations);
    }

    private static bool MatchesReferencePoint(ModelVector3D reference, ModelPoint endpoint)
    {
        const double tolerance = 1e-8;
        return Math.Abs(reference.X - endpoint.X) <= tolerance && Math.Abs(reference.Y - endpoint.Y) <= tolerance;
    }
}
