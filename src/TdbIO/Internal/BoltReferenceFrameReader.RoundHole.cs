namespace TdbIO.Internal;

internal static partial class BoltReferenceFrameReader
{
    private static ModelBoltFrame? ResolveFromRoundHoleExtent(ModelBolt bolt, ModelVector3D origin, ModelVector3D x,
        PositioningRow position, out List<PassagePart>? parts)
    {
        parts = null;
        if (bolt.StoredAttributes?.RoundHoleDiameter is not { } diameter ||
            bolt.Penetrations is not [var first, var second] ||
            ReadPassageReference(first, catalog: null) is not { } a ||
            ReadPassageReference(second, catalog: null) is not { } b)
            return null;

        var (plate, member, penetration) = a.Geometry.Plate is not null ? (a, b, first) : (b, a, second);
        if (plate.Geometry is not { Plate: { } geometry, AllowTiltedPlate: true } ||
            member.Geometry.Member is null || !IsRound(penetration.First) || !IsRound(penetration.Second))
            return null;

        double span = plate.FirstPoint.Z - plate.SecondPoint.Z;
        double thickness = geometry.Thickness;
        if (!(span > thickness + FaceTolerance))
            return null;

        // The axial span of a round hole is (thickness + diameter * sin(angle)) / cos(angle).
        // Solve for the positive cosine, then find the unit Z axes perpendicular to X with that projection.
        double sumOfSquares = span * span + diameter * diameter;
        double cosine = (span * thickness + diameter * Math.Sqrt(sumOfSquares - thickness * thickness)) / sumOfSquares;
        var normal = geometry.Normal;
        if (RelativeTo(normal, Scale(x, normal.Dot(x))).Unit() is not { } projectedNormal)
            return null;
        double normalComponent = cosine / normal.Dot(projectedNormal);
        if (!(normalComponent > AxisTolerance && normalComponent <= 1))
            return null;

        double tangentComponent = Math.Sqrt(1 - normalComponent * normalComponent);
        var tangent = x.Cross(projectedNormal);
        var axisOrigin = plate.FirstPoint with { Z = 0 };
        double radius = diameter / 2;
        ModelBoltFrame? resolved = null;
        ReadOnlySpan<int> signs = [-1, 1];
        foreach (int normalSign in signs)
        foreach (int tangentSign in signs)
        {
            var z = Translate(Scale(projectedNormal, normalSign * normalComponent), tangent, tangentSign * tangentComponent);
            if (resolved is { } previous && Close(previous.AxisZ, z))
                continue;

            var frame = CreateFrame(origin, x, z.Cross(x), z, position);
            if (!member.Matches(frame) ||
                IntersectPlate(frame, axisOrigin, geometry, allowTilted: true, edgeTolerance: radius + FaceTolerance) is not { } ends)
                continue;

            // The extreme points on the hole boundary have a larger axial range than the centerline.
            double halfRange = radius * double.Hypot(normal.Dot(x), normal.Dot(frame.AxisY)) / Math.Abs(normal.Dot(z));
            if (!Close(Translate(ends.First, z, halfRange), frame.ToModelPoint(plate.FirstPoint)) ||
                !Close(Translate(ends.Second, z, -halfRange), frame.ToModelPoint(plate.SecondPoint)))
                continue;

            if (resolved.HasValue)
                return null;
            resolved = frame;
        }

        if (resolved.HasValue)
            parts = [a.Geometry, b.Geometry];
        return resolved;
    }

    private static bool IsRound(ModelBoltHole hole) =>
        hole is { LongHoleDir: 0, LongHoleType: 0, ShorteningLength: 0 };
}
