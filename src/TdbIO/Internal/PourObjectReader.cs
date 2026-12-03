namespace TdbIO.Internal;

internal static class PourObjectReader
{
    private const int PourTableKey = 100;
    private const int PourRowSize = 90;
    private const int PourClassOffset = 4;
    private const int PourTypeOffset = 46;
    private const int PourMemberRelationType = 99;

    internal static void Link(IReadOnlyList<TableSection> sections, IReadOnlyList<ModelPourObject> pours)
    {
        if (pours.Count == 0) return;

        var attributes = TableRowIndex.Create(sections, PourTableKey, PourRowSize);
        var memberIds = sections
            .Where(section => section.Key == RelationRow.TableKey && section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && Bytes.I32(row.Body.Span, 4) == PourMemberRelationType)
            .ToLookup(row => Bytes.I32(row.Body.Span, 12), row => Bytes.I32(row.Body.Span, 8));

        foreach (var pour in pours)
        {
            if (TableRowIndex.FindUnique(attributes, pour.Id) is { } row)
            {
                var body = row.Body.Span;
                pour.Class = Bytes.I32(body, PourClassOffset);
                // Read the terminated name without assuming the width of its slot among the remaining fields.
                if (body[PourTypeOffset..].IndexOf((byte)0) >= 0)
                    pour.PourType = Bytes.Text(body, PourTypeOffset, body.Length - PourTypeOffset,
                        row.Text?.Encoding, row.Text?.CodePage);
            }

            var related = new List<int>();
            var seen = new HashSet<int>();
            foreach (int id in memberIds[pour.Id])
            {
                if (id > 0 && seen.Add(id)) related.Add(id);
            }
            pour.RelatedObjectIds = related.AsReadOnly();
        }
    }
}
