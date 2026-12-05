namespace TdbIO.Internal;

internal static partial class BoltReferenceFrameReader
{
    internal static ModelBoltHoleGeometry ResolveHoleGeometry(ModelBolt bolt, ProfileCatalogDocument? catalog)
    {
        var passages = new List<ModelBoltPassage>();
        var rims = new List<ModelBoltRoundHoleRim>();
        var exitRims = new List<ModelBoltRoundHoleRim>();
        var slots = new List<ModelBoltSlotRim>();
        var exitSlots = new List<ModelBoltSlotRim>();
        var slotSettings = ReadSlotSettings(bolt);
        var extended = bolt.Penetrations.FirstOrDefault(reference => reference.ExtendedExitZ.HasValue);
        double radius = bolt.StoredAttributes?.RoundHoleDiameter is { } diameter ? diameter / 2 : 0;
        // In the validated legacy layout, a group with this tag on every stored boundary is oversized and circular.
        bool oversizedGroup = bolt.Holes.Count != 0 && bolt.Holes.All(IsOversized);
        var roundParts = radius > 0
            ? bolt.Penetrations.GroupBy(penetration => penetration.First.PartId)
                .Where(part => part.All(penetration => oversizedGroup
                    ? IsOversized(penetration.First) && IsOversized(penetration.Second)
                    : IsRound(penetration.First) && IsRound(penetration.Second)))
                .Select(part => part.Key).ToHashSet()
            : null;

        foreach (var (passage, frame, firstNormal, secondNormal) in EnumerateResolvedPassages(bolt, catalog))
        {
            passages.Add(passage);
            if (roundParts?.Contains(passage.Part.Id) != true) continue;
            BoltHoleSettingsRow? slot = slotSettings?.GetValueOrDefault(passage.Part.Id);
            AddRim(passage, frame, firstNormal, slot, atSecondEndpoint: false);
            AddRim(passage, frame, secondNormal, slot, atSecondEndpoint: true);
        }
        return new(passages.AsReadOnly(), rims.AsReadOnly())
        {
            RoundHoleExitRims = exitRims.AsReadOnly(),
            SlotRims = slots.AsReadOnly(),
            SlotExitRims = exitSlots.AsReadOnly(),
        };

        void AddRim(ModelBoltPassage passage, ModelBoltFrame frame, ModelVector3D? faceNormal,
            BoltHoleSettingsRow? slot, bool atSecondEndpoint)
        {
            if (faceNormal is not { } normal) return;
            double alignment = frame.AxisZ.Dot(normal);
            if (!(Math.Abs(alignment) > AxisTolerance)) return;

            var x = RelativeTo(frame.AxisX, Scale(frame.AxisZ, frame.AxisX.Dot(normal) / alignment));
            var y = RelativeTo(frame.AxisY, Scale(frame.AxisZ, frame.AxisY.Dot(normal) / alignment));
            if (slot is { Id: > 0 } setting)
            {
                if (!setting.TryGetCenteredSlot(out bool alongX, out double extension)) return;
                ModelVector3D? extendedCutEnd = null;
                if (extended.First.PartId == passage.Part.Id && extended.ExtendedExitZ is { } endZ)
                {
                    double currentEnd = frame.AxisZ.Dot(RelativeTo(passage.Second, frame.Origin));
                    if (endZ < currentEnd)
                        extendedCutEnd = Translate(passage.Second, frame.AxisZ, endZ - currentEnd);
                }
                var along = alongX ? x : y;
                var across = alongX ? y : Negate(x);
                var slotDestination = atSecondEndpoint ? exitSlots : slots;
                slotDestination.Add(new(passage, Scale(along, radius), Scale(across, radius), Scale(along, extension / 2))
                {
                    AtSecondEndpoint = atSecondEndpoint,
                    ExtendedCutEnd = extendedCutEnd,
                });
                return;
            }

            var destination = atSecondEndpoint ? exitRims : rims;
            destination.Add(new ModelBoltRoundHoleRim(passage, Scale(x, radius), Scale(y, radius))
            {
                AtSecondEndpoint = atSecondEndpoint,
            });
        }
    }

    private static Dictionary<int, BoltHoleSettingsRow>? ReadSlotSettings(ModelBolt bolt)
    {
        if (bolt.HoleSettings.Count == 0 || bolt.Penetrations.Count > bolt.HoleSettings.Count ||
            !bolt.HoleSettings.Any(setting => setting.IsSelected && setting.Definition is { TypeCode: 0 }))
            return null;

        // Each confirmed boundary pair occupies one settings index in hole-number order.
        var parts = new HashSet<int>();
        var slots = new Dictionary<int, BoltHoleSettingsRow>();
        for (int i = 0; i < bolt.Penetrations.Count; i++)
        {
            int id = bolt.Penetrations[i].First.PartId;
            if (!parts.Add(id)) return null;
            if (bolt.HoleSettings[i] is { IsSelected: true, Definition: { TypeCode: 0 } setting } &&
                (setting.LongHoleX != 0 || setting.LongHoleY != 0 || setting.Raw16 != 0 || setting.Raw20 != 0 || setting.Raw24 != 0))
                slots.Add(id, setting);
        }
        return slots;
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
            member.Geometry.Member is null || !IsRound(penetration.First) || !IsRound(penetration.Second) ||
            ReadSlotSettings(bolt)?.ContainsKey(penetration.First.PartId) == true)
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

    private static bool IsOversized(ModelBoltHole hole) =>
        hole is { LongHoleDir: 0, LongHoleType: 1, ShorteningLength: 0 };
}
