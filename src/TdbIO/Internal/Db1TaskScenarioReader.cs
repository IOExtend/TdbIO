namespace TdbIO.Internal;

internal static class Db1TaskScenarioReader
{
    private const int HierarchyDefinitionTable = 91;
    private const int HierarchyDefinitionSize = 224;
    private const int HierarchyObjectTable = 92;
    private const int HierarchyObjectSize = 96;
    private const int ExtendedHierarchyObjectSize = 272;
    private const int LegacyScenarioNameWidth = 80;
    private const int ExtendedScenarioNameWidth = 256;
    internal const int DefinitionRelation = 86;
    internal const int MembershipRelation = 87;
    private const int ScenarioKind = 4;

    internal static IReadOnlyList<Db1TaskScenario> Read(ReadOnlySpan<byte> payload, IReadOnlyList<TableSection> sections)
    {
        if (!sections.Any(section => section.Key == HierarchyObjectTable && section.Rows.Count > 0))
            return [];

        var relations = sections
            .Where(section => section.Key == RelationRow.TableKey && section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && Bytes.I32(row.Body.Span, 4) is DefinitionRelation or MembershipRelation)
            .ToList();
        var rows = ReadRows(sections, relations);
        if (rows.Count == 0) return [];

        var tasks = TableRowIndex.Create(sections, Db1TaskReader.TaskTable, Db1TaskReader.TaskSize);
        var memberships = ReadMemberships(relations)
            .Where(link => rows.ContainsKey(link.ScenarioId) && Db1TaskReader.FindTask(tasks, link.TaskId) is not null)
            .ToLookup(link => link.ScenarioId, link => link.TaskId);
        var result = new List<Db1TaskScenario>(rows.Count);
        foreach (var (id, row) in rows.OrderBy(pair => pair.Value.Offset))
            result.Add(new(row, id, ReadName(payload, row), memberships[id].Distinct().ToList().AsReadOnly()));
        return result.AsReadOnly();
    }

    internal static IEnumerable<(int ScenarioId, int TaskId)> ReadMemberships(IEnumerable<TableRow> relations) =>
        relations.Where(row => Bytes.I32(row.Body.Span, 4) == MembershipRelation)
            .Select(row => (Bytes.I32(row.Body.Span, 8), Bytes.I32(row.Body.Span, 12)));

    internal static Dictionary<int, TableRow> ReadRows(IReadOnlyList<TableSection> sections, List<TableRow> relations)
    {
        var definitions = TableRowIndex.Create(sections, HierarchyDefinitionTable, HierarchyDefinitionSize);
        var objects = TableRowIndex.Create(sections, HierarchyObjectTable, HierarchyObjectSize,
            alternateRowSize: ExtendedHierarchyObjectSize);
        var definitionLinks = relations.Where(row => Bytes.I32(row.Body.Span, 4) == DefinitionRelation)
            .ToLookup(row => Bytes.I32(row.Body.Span, 12));
        var result = new Dictionary<int, TableRow>();
        foreach (var group in objects)
        {
            int id = group.Key;
            if (TableRowIndex.FindUnique(objects, id) is { } row &&
                TableRowIndex.FindUnique(definitionLinks, id) is { } link &&
                TableRowIndex.FindUnique(definitions, Bytes.I32(link.Body.Span, 8)) is { } definition &&
                Bytes.I32(definition.Body.Span, 204) == ScenarioKind)
                result.Add(id, row);
        }
        return result;
    }

    internal static string? ReadName(ReadOnlySpan<byte> payload, TableRow row)
    {
        const int offset = 4;
        int capacity = row.Body.Length == HierarchyObjectSize ? LegacyScenarioNameWidth : ExtendedScenarioNameWidth;
        int width = row.Body.Span.Slice(offset, capacity).IndexOf((byte)0);
        return width > 0 ? Bytes.Text(payload, row.Offset + 1 + offset, width, row.TextEncoding, row.Text?.CodePage) : null;
    }
}
