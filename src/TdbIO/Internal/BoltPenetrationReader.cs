namespace TdbIO.Internal;

internal static class BoltPenetrationReader
{
    public static IReadOnlyList<ModelBoltPenetration> Read(IReadOnlyList<ModelBoltHole> holes, IReadOnlyList<ModelBoltHoleSpan> spans)
    {
        if (spans.Count != 1 || spans[0].HoleRecordCount != holes.Count || holes.Count == 0 || holes.Count % 2 != 0)
            return [];

        var ordered = holes.OrderBy(hole => hole.No).ToArray();
        var penetrations = new ModelBoltPenetration[ordered.Length / 2];
        for (int i = 0; i < ordered.Length; i += 2)
        {
            var first = ordered[i];
            var second = ordered[i + 1];
            double length = first.PointZ - second.PointZ;
            if (first.No != i + 1 || second.No != i + 2 || first.PartId != second.PartId || first.PartId <= 0 ||
                !double.IsFinite(length) || length <= 0 || length != -second.Length)
                return [];

            penetrations[i / 2] = new ModelBoltPenetration(first, second);
        }
        return Array.AsReadOnly(penetrations);
    }
}
