namespace TdbIO.Internal;

internal static partial class BoltReferenceFrameReader
{
    private static bool IsBentPlateReference(ModelBoltPenetration reference) =>
        reference is { FirstLocalPoint: not null, SecondLocalPoint: not null, First.Part: { IsCuttingOperand: false, BentPlateGeometry: not null } };

    private static ModelPlateGeometry? MatchBentPlateLeg(ModelBoltFrame frame, ModelBoltPenetration reference)
    {
        var bent = reference.First.Part!.BentPlateGeometry!;
        bool first = Matches(frame, reference, bent.FirstLeg);
        bool second = Matches(frame, reference, bent.SecondLeg);
        return first == second ? null : first ? bent.FirstLeg : bent.SecondLeg;
    }

    private static IEnumerable<PassagePart> ReadBentPlatePassageParts(ModelBolt bolt, ModelBoltFrame frame) =>
        bolt.Penetrations.Where(IsBentPlateReference)
            .Select(reference => new PassagePart(reference.First.Part!, Plate: MatchBentPlateLeg(frame, reference)))
            .Where(part => part.Plate is not null)
            .DistinctBy(part => part.Part.Id);

    private static ModelBoltFrame? ResolveFromBentPlate(ModelBolt bolt, ModelVector3D origin, ModelVector3D x,
        PositioningRow position, ModelBoltPenetration[] plates)
    {
        var references = bolt.Penetrations.Where(IsBentPlateReference).ToArray();
        if (references.Length == 0)
            return null;

        var bent = references[0].First.Part!.BentPlateGeometry!;
        return ResolveCandidates(origin, x, position, [bent.FirstLeg.Normal, bent.SecondLeg.Normal],
            frame => references.All(reference => MatchBentPlateLeg(frame, reference) is not null) &&
                plates.All(reference => Matches(frame, reference)));
    }
}
