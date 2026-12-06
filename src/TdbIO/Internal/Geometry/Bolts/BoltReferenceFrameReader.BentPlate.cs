namespace TdbIO.Internal;

internal static partial class BoltReferenceFrameReader
{
    private static bool IsBentPlateReference(ModelBoltPenetration reference) =>
        reference is { FirstLocalPoint: not null, SecondLocalPoint: not null, First.Part: { IsCuttingOperand: false, BentPlateGeometry: not null } };

    private static ModelPlateGeometry? MatchBentPlateLeg(ModelBoltFrame frame, ModelBoltPenetration reference,
        bool allowCrease)
    {
        var bent = reference.First.Part!.BentPlateGeometry!;
        bool first = MatchesLeg(bent.FirstLeg);
        bool second = MatchesLeg(bent.SecondLeg);
        return first == second ? null : first ? bent.FirstLeg : bent.SecondLeg;

        bool MatchesLeg(ModelPlateGeometry leg)
        {
            if (Matches(frame, reference, leg)) return true;

            // Both stored endpoints can have the same submicron axial shift as the rounded BPL anchor.
            // The span must still agree with the plate thickness before accepting that shift.
            double normalSpan = reference.Length * Math.Abs(frame.AxisZ.Dot(leg.Normal));
            if (!(Math.Abs(normalSpan - leg.Thickness) <= FaceTolerance)) return false;
            if (Matches(frame, reference, leg, planeTolerance: BentPlateReader.AnchorTolerance)) return true;

            return allowCrease &&
                IntersectPlate(frame, reference.FirstLocalPoint!.Value with { Z = 0 }, leg, creasePlate: bent) is
                    { Source: ModelBoltPassageSource.BentPlateCrease } segment &&
                MatchesAnchor(segment.First, reference.FirstLocalPoint.Value) &&
                MatchesAnchor(segment.Second, reference.SecondLocalPoint!.Value);
        }

        bool MatchesAnchor(ModelVector3D modelPoint, ModelVector3D localPoint)
        {
            var delta = RelativeTo(modelPoint, frame.ToModelPoint(localPoint));
            const double tolerance = BentPlateReader.AnchorTolerance;
            return delta.Dot(delta) <= tolerance * tolerance;
        }
    }

    private static bool IsInsideBentPlateCrease(ModelVector3D point, ModelBentPlateGeometry bent, ModelPlateGeometry leg)
    {
        var outerCrease = bent.NegativeSide[1];
        var innerCrease = bent.NegativeSide[4];
        var outerEnd = ReferenceEquals(leg, bent.FirstLeg) ? bent.NegativeSide[0] : bent.NegativeSide[2];
        if (RelativeTo(outerCrease, outerEnd).Unit() is not { } along)
            return false;

        double fromInner = RelativeTo(point, innerCrease).Dot(along);
        double toOuter = RelativeTo(outerCrease, point).Dot(along);
        double across = RelativeTo(point, innerCrease).Dot(bent.WidthAxis);
        return fromInner >= -FaceTolerance && toOuter > FaceTolerance &&
            across > FaceTolerance && across < bent.Width - FaceTolerance;
    }

    private static IEnumerable<PassagePart> ReadBentPlatePassageParts(ModelBolt bolt, ModelBoltFrame frame)
    {
        var slots = ReadSlotSettings(bolt);
        return bolt.Penetrations.Where(IsBentPlateReference).Select(reference =>
        {
            var part = reference.First.Part!;
            bool allowCrease = AllowsCreaseOpening(bolt, reference, slots);
            return new PassagePart(part, Plate: MatchBentPlateLeg(frame, reference, allowCrease), AllowBentPlateCrease: allowCrease);
        }).Where(part => part.Plate is not null).DistinctBy(part => part.Part.Id);
    }

    private static ModelBoltFrame? ResolveFromBentPlate(ModelBolt bolt, ModelVector3D origin, ModelVector3D x,
        PositioningRow position, ModelBoltPenetration[] plates)
    {
        var references = bolt.Penetrations.Where(IsBentPlateReference).ToArray();
        if (references.Length == 0)
            return null;

        var slots = ReadSlotSettings(bolt);
        var bent = references[0].First.Part!.BentPlateGeometry!;
        return ResolveCandidates(origin, x, position, [bent.FirstLeg.Normal, bent.SecondLeg.Normal],
            frame => references.All(reference => MatchBentPlateLeg(frame, reference,
                    AllowsCreaseOpening(bolt, reference, slots)) is not null) &&
                plates.All(reference => Matches(frame, reference)));
    }

    private static bool AllowsCreaseOpening(ModelBolt bolt, ModelBoltPenetration reference,
        Dictionary<int, BoltHoleSettingsRow>? settings)
    {
        if (settings?.TryGetValue(reference.First.PartId, out var setting) == true)
            return setting.TryGetCenteredSlot(out _, out _);
        return bolt.StoredAttributes?.RoundHoleDiameter is > 0 && IsRound(reference.First) && IsRound(reference.Second);
    }
}
