namespace TdbIO.Internal;

internal static class Db1TaskReader
{
    private const int TaskTable = 87;
    private const int TaskSize = 332;
    private const int TaskType = 80;
    private const int TaskMemberRelation = 80;
    private const int HierarchyDefinitionTable = 91;
    private const int HierarchyDefinitionSize = 224;
    private const int HierarchyObjectTable = 92;
    private const int HierarchyObjectSize = 96;
    private const int ExtendedHierarchyObjectSize = 272;
    private const int DefinitionRelation = 86;
    private const int HierarchyMemberRelation = 87;
    private const int ScenarioKind = 4;

    internal static IReadOnlyList<Db1Task> Read(ReadOnlySpan<byte> payload, IReadOnlyList<TableSection> sections)
    {
        var tasks = TableRowIndex.Create(sections, TaskTable, TaskSize);
        if (tasks.Count == 0) return [];

        var relations = sections
            .Where(section => section.Key == RelationRow.TableKey && section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && Bytes.I32(row.Body.Span, 4) is TaskMemberRelation or DefinitionRelation or HierarchyMemberRelation)
            .ToList();
        var members = relations.Where(row => Bytes.I32(row.Body.Span, 4) == TaskMemberRelation)
            .ToLookup(row => Bytes.I32(row.Body.Span, 8), row => Bytes.I32(row.Body.Span, 12));
        var scenarioIds = ReadScenarioIds(sections, relations);
        var scenarios = relations.Where(row => Bytes.I32(row.Body.Span, 4) == HierarchyMemberRelation &&
                scenarioIds.Contains(Bytes.I32(row.Body.Span, 8)))
            .ToLookup(row => Bytes.I32(row.Body.Span, 12), row => Bytes.I32(row.Body.Span, 8));

        var result = new List<Db1Task>(tasks.Count);
        foreach (var group in tasks)
        {
            int id = group.Key;
            if (TableRowIndex.FindUnique(tasks, id) is not { } row || Bytes.I32(row.Body.Span, 4) != TaskType)
                continue;
            var body = row.Body.Span;
            string name = Bytes.Text(payload, row.Offset + 1 + 8, 60, row.TextEncoding, row.Text?.CodePage);
            var candidates = scenarios[id].Distinct().Take(2).ToArray();
            result.Add(new Db1Task(row, id, name, ReadDate(body, 284), ReadDate(body, 288),
                ReadDate(body, 292), ReadDate(body, 296),
                candidates.Length == 1 ? candidates[0] : null,
                members[id].Where(memberId => memberId > 0).ToList().AsReadOnly()));
        }
        return result.AsReadOnly();
    }

    private static HashSet<int> ReadScenarioIds(IReadOnlyList<TableSection> sections, List<TableRow> relations)
    {
        var definitions = TableRowIndex.Create(sections, HierarchyDefinitionTable, HierarchyDefinitionSize);
        var objects = TableRowIndex.Create(sections, HierarchyObjectTable, HierarchyObjectSize,
            alternateRowSize: ExtendedHierarchyObjectSize);
        var definitionLinks = relations.Where(row => Bytes.I32(row.Body.Span, 4) == DefinitionRelation)
            .ToLookup(row => Bytes.I32(row.Body.Span, 12));
        var result = new HashSet<int>();
        foreach (var group in objects)
        {
            int id = group.Key;
            if (TableRowIndex.FindUnique(objects, id) is not null &&
                TableRowIndex.FindUnique(definitionLinks, id) is { } link &&
                TableRowIndex.FindUnique(definitions, Bytes.I32(link.Body.Span, 8)) is { } definition &&
                Bytes.I32(definition.Body.Span, 204) == ScenarioKind)
                result.Add(id);
        }
        return result;
    }

    private static DateTimeOffset? ReadDate(ReadOnlySpan<byte> body, int at)
    {
        uint seconds = Bytes.U32(body, at);
        return seconds == 0 ? null : DateTimeOffset.FromUnixTimeSeconds(seconds);
    }
}
