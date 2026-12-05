namespace TdbIO.Internal;

internal static class WeldConnectionReader
{
    internal const int TableKey = 32;
    private const int WeldConnectionType = 13;

    internal static void Link(IReadOnlyList<TableSection> sections,
        IReadOnlyDictionary<int, ModelWeld> welds, IReadOnlyDictionary<int, ModelPart> parts)
    {
        if (welds.Count == 0) return;

        var seen = new HashSet<(int WeldId, int PartId)>();
        var partsByWeld = new Dictionary<ModelWeld, List<ModelPart>>();
        var weldsByPart = new Dictionary<ModelPart, List<ModelWeld>>();
        foreach (var section in sections)
        {
            if (section.Key != TableKey || section.RowSize != RelationRow.ExpectedRowSize) continue;

            foreach (var row in section.Rows)
            {
                if (!row.IsActive) continue;
                ReadOnlySpan<byte> body = row.Body.Span;
                if (Bytes.I32(body, 4) != WeldConnectionType) continue;

                int weldId = Bytes.I32(body, 8);
                int partId = Bytes.I32(body, 12);
                if (!welds.TryGetValue(weldId, out var weld) || !parts.TryGetValue(partId, out var part) ||
                    !seen.Add((weldId, partId)))
                    continue;

                if (!partsByWeld.TryGetValue(weld, out var connectedParts))
                    partsByWeld.Add(weld, connectedParts = []);
                connectedParts.Add(part);

                if (!weldsByPart.TryGetValue(part, out var partWelds))
                    weldsByPart.Add(part, partWelds = []);
                partWelds.Add(weld);
            }
        }

        foreach (var (weld, connectedParts) in partsByWeld)
            weld.ConnectedParts = connectedParts.AsReadOnly();
        foreach (var (part, partWelds) in weldsByPart)
            part.Welds = partWelds.AsReadOnly();
    }
}
