namespace TdbIO.Internal;

internal static partial class BoltReferenceFrameReader
{
    internal static ModelBoltHoleGeometry ResolveHoleGeometry(ModelBolt bolt, ProfileCatalogDocument? catalog,
        bool includeRims)
    {
        var passages = new List<ModelBoltPassage>();
        var rims = new List<ModelBoltRoundHoleRim>();
        var exitRims = new List<ModelBoltRoundHoleRim>();
        double radius = includeRims && bolt.StoredAttributes?.RoundHoleDiameter is { } diameter ? diameter / 2 : 0;
        var roundParts = radius > 0
            ? bolt.Penetrations.GroupBy(penetration => penetration.First.PartId)
                .Where(part => part.All(penetration => IsRound(penetration.First) && IsRound(penetration.Second)))
                .Select(part => part.Key).ToHashSet()
            : null;

        foreach (var (index, part, segment, frame) in EnumeratePassages(bolt, includeSectionMembers: true, catalog))
        {
            var passage = new ModelBoltPassage(index, part, segment.First, segment.Second, ModelBoltPassageSource.BaseGeometry);
            passages.Add(passage);
            AddRims(passage, frame, segment.FirstFaceNormal, segment.SecondFaceNormal);
        }
        if (passages.Count == 0)
        {
            foreach (var (split, frame, firstFaceNormal, secondFaceNormal) in EnumerateSplitPlatePassages(bolt))
            {
                var passage = new ModelBoltPassage(split.PatternPointIndex, split.Part, split.Start, split.End,
                    ModelBoltPassageSource.SplitPlate);
                passages.Add(passage);
                AddRims(passage, frame, firstFaceNormal, secondFaceNormal);
            }
        }
        return new(passages.AsReadOnly(), rims.AsReadOnly())
        {
            RoundHoleExitRims = exitRims.AsReadOnly(),
        };

        void AddRims(ModelBoltPassage passage, ModelBoltFrame frame,
            ModelVector3D? firstFaceNormal, ModelVector3D? secondFaceNormal)
        {
            if (roundParts?.Contains(passage.Part.Id) != true) return;
            AddRim(passage, frame, firstFaceNormal, rims, atSecondEndpoint: false);
            AddRim(passage, frame, secondFaceNormal, exitRims, atSecondEndpoint: true);
        }

        void AddRim(ModelBoltPassage passage, ModelBoltFrame frame, ModelVector3D? faceNormal,
            List<ModelBoltRoundHoleRim> destination, bool atSecondEndpoint)
        {
            if (faceNormal is not { } normal) return;
            double alignment = frame.AxisZ.Dot(normal);
            if (!(Math.Abs(alignment) > AxisTolerance)) return;

            var x = RelativeTo(frame.AxisX, Scale(frame.AxisZ, frame.AxisX.Dot(normal) / alignment));
            var y = RelativeTo(frame.AxisY, Scale(frame.AxisZ, frame.AxisY.Dot(normal) / alignment));
            destination.Add(new ModelBoltRoundHoleRim(passage, Scale(x, radius), Scale(y, radius))
            {
                AtSecondEndpoint = atSecondEndpoint,
            });
        }
    }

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
