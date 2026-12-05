namespace TdbIO.Internal;

internal static class Db1PhaseDefinitionReader
{
    private const int ExpectedRowSize = 992;
    private const int NameOffset = 8;
    internal const int CommentNameCode = 0x73dc0c3f;
    private static readonly uint[] Descriptors = [1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    internal static IEnumerable<TableRow> ReadRows(IReadOnlyList<TableSection> sections) =>
        sections.Where(section => section.Key is null && section.RowSize == ExpectedRowSize &&
            section.Descriptors.SequenceEqual(Descriptors)).SelectMany(section => section.Rows);

    internal static IEnumerable<Db1PhaseDefinition> Read(ReadOnlyMemory<byte> payload, IReadOnlyList<TableSection> sections,
        bool activeOnly = false)
    {
        var rows = ReadRows(sections).Where(row => !activeOnly || row.IsActive).ToList();
        var activeIds = rows.Where(row => row.IsActive).GroupBy(row => Bytes.I32(row.Body.Span, 0))
            .Where(group => group.Key > 0 && group.Count() == 1).Select(group => group.Key).ToHashSet();
        var comments = ReadComments(sections, activeIds);
        foreach (var row in rows)
        {
            var definition = ReadDefinition(payload.Span, row);
            yield return row.IsActive ? definition with { Comment = comments.GetValueOrDefault(definition.Id) } : definition;
        }
    }

    private static Db1PhaseDefinition ReadDefinition(ReadOnlySpan<byte> payload, TableRow row)
    {
        var body = row.Body.Span;
        long nameOffset = row.Offset + 1 + NameOffset;
        int length = body[NameOffset..].IndexOf((byte)0);
        if (length < 0) throw FormatError.At("Phase name has no terminator", nameOffset);
        return new Db1PhaseDefinition(row, Bytes.I32(body, 0), Bytes.I32(body, 4),
            Bytes.Text(payload, nameOffset, length, row.TextEncoding, row.Text?.CodePage));
    }

    private static Dictionary<int, string> ReadComments(IReadOnlyList<TableSection> sections, HashSet<int> activeIds)
    {
        if (activeIds.Count == 0) return [];

        var associations = sections
            .Where(section => section.Key == StrAttrRow.TableKey && section.RowSize == StrAttrRow.ExpectedRowSize)
            .SelectMany(section => section.Rows).Where(row => row.IsActive)
            .Select(row => row.AsStrAttr())
            .Where(attr => attr.NameId == CommentNameCode && activeIds.Contains(attr.FatherId))
            .GroupBy(attr => attr.FatherId).Where(group => group.Count() == 1).Select(group => group.First())
            .ToList();
        if (associations.Count == 0) return [];

        var values = TableRowIndex.Create(sections, StrAttrAttrRow.TableKey, StrAttrAttrRow.ExpectedRowSize);
        var comments = new Dictionary<int, string>(associations.Count);
        foreach (var attr in associations)
        {
            if (TableRowIndex.FindUnique(values, attr.AttrId) is { } value && IsCommentValue(value))
                comments.Add(attr.FatherId, value.AsStrAttrAttr().Value);
        }
        return comments;
    }

    internal static bool IsCommentValue(TableRow value) => value.Body.Span.Slice(8, 8).SequenceEqual("COMMENT\0"u8);
}
