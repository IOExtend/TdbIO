namespace TdbIO.Internal;

internal static class Db1TaskReader
{
    internal const int TaskTable = 87;
    internal const int TaskSize = 332;
    internal const int TaskType = 80;
    private const int TaskMemberRelation = 80;
    private const int HierarchyDefinitionTable = 91;
    private const int HierarchyDefinitionSize = 224;
    private const int HierarchyObjectTable = 92;
    private const int HierarchyObjectSize = 96;
    private const int ExtendedHierarchyObjectSize = 272;
    private const int LegacyScenarioNameWidth = 80;
    private const int ExtendedScenarioNameWidth = 256;
    private const int DefinitionRelation = 86;
    private const int HierarchyMemberRelation = 87;
    private const int ScenarioKind = 4;
    private const int DescriptionOffset = 276;
    private const int UrlOffset = 280;

    internal static IReadOnlyList<Db1Task> Read(ReadOnlySpan<byte> payload, IReadOnlyList<TableSection> sections)
    {
        var tasks = TableRowIndex.Create(sections, TaskTable, TaskSize);
        if (tasks.Count == 0) return [];
        var objects = TableRowIndex.Create(sections, ObjectRow.TableKey, ObjectRow.ExpectedRowSize, includeId: tasks.Contains);

        var relations = sections
            .Where(section => section.Key == RelationRow.TableKey && section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && Bytes.I32(row.Body.Span, 4) is TaskMemberRelation or DefinitionRelation or HierarchyMemberRelation)
            .ToList();
        var members = relations.Where(row => Bytes.I32(row.Body.Span, 4) == TaskMemberRelation)
            .ToLookup(row => Bytes.I32(row.Body.Span, 8), row => Bytes.I32(row.Body.Span, 12));
        var scenarioRows = ReadScenarioRows(sections, relations);
        var attributes = Db1TaskAttributeReader.Read(payload, sections, tasks);
        var taskText = ReadTaskText(sections, tasks);
        var scenarioNames = new Dictionary<int, string?>();
        var scenarios = relations.Where(row => Bytes.I32(row.Body.Span, 4) == HierarchyMemberRelation &&
                scenarioRows.ContainsKey(Bytes.I32(row.Body.Span, 8)))
            .ToLookup(row => Bytes.I32(row.Body.Span, 12), row => Bytes.I32(row.Body.Span, 8));

        var result = new List<Db1Task>(tasks.Count);
        foreach (var group in tasks)
        {
            int id = group.Key;
            if (FindTask(tasks, id) is not { } row)
                continue;
            var body = row.Body.Span;
            string name = Bytes.Text(payload, row.Offset + 1 + 8, 60, row.TextEncoding, row.Text?.CodePage);
            var candidates = scenarios[id].Distinct().Take(2).ToArray();
            int? scenarioId = candidates.Length == 1 ? candidates[0] : null;
            string? scenarioName = null;
            if (scenarioId is int scenario && !scenarioNames.TryGetValue(scenario, out scenarioName))
            {
                scenarioName = ReadScenarioName(payload, scenarioRows[scenario]);
                scenarioNames.Add(scenario, scenarioName);
            }
            int completion = Bytes.I32(body, 264);
            string? externalIdText = attributes.ReadText(id, Db1TaskAttributeReader.Field.ExternalIdText);
            result.Add(new Db1Task(row, id, name, ReadDate(body, 284), ReadDate(body, 288),
                ReadDate(body, 292), ReadDate(body, 296), scenarioId,
                members[id].Where(memberId => memberId > 0).ToList().AsReadOnly())
            {
                ObjectGuid = TableRowIndex.FindUniqueObjectGuid(objects, id, TaskType),
                ActivityCode = attributes.ReadText(id, Db1TaskAttributeReader.Field.ActivityCode),
                ExternalIdText = externalIdText,
                ExternalIds = ReadExternalIds(externalIdText),
                ScenarioName = scenarioName,
                CompletionPercentage = completion is >= 0 and <= 100 ? completion : null,
                TrackingMode = attributes.ReadText(id, Db1TaskAttributeReader.Field.TrackingMode) switch
                {
                    "Automatic" => Db1TaskTrackingMode.Automatic,
                    "Manual" => Db1TaskTrackingMode.Manual,
                    "LinkedToObjects" => Db1TaskTrackingMode.LinkedToObjects,
                    _ => null,
                },
                LegacyAutomaticCompletion = ReadTextFlag(attributes.ReadText(id, Db1TaskAttributeReader.Field.LegacyAutomaticCompletion)),
                HasFixedScheduleEnd = ReadTextFlag(attributes.ReadText(id, Db1TaskAttributeReader.Field.HasFixedScheduleEnd)),
                IsScheduleLocked = ReadTextFlag(attributes.ReadText(id, Db1TaskAttributeReader.Field.IsScheduleLocked)),
                DependencyBehavior = attributes.ReadNumber(id, Db1TaskAttributeReader.Field.DependencyBehavior) switch
                {
                    0 => Db1TaskDependencyBehavior.ForwardOnly,
                    1 => Db1TaskDependencyBehavior.ForwardAndBackward,
                    _ => null,
                },
                WorkTypeCode = attributes.ReadText(id, Db1TaskAttributeReader.Field.WorkTypeCode),
                WorkTypeName = attributes.ReadText(id, Db1TaskAttributeReader.Field.WorkTypeName),
                PlannedWorkAmount = ReadAmount(body, 304),
                ActualWorkAmount = ReadAmount(body, 312),
                WorkQuantity = attributes.ReadNumber(id, Db1TaskAttributeReader.Field.WorkQuantity),
                PlannedProductionRate = attributes.ReadNumber(id, Db1TaskAttributeReader.Field.PlannedProductionRate),
                PlannedWorkDuration = attributes.ReadNumber(id, Db1TaskAttributeReader.Field.PlannedWorkDuration),
                ActualProductionRate = attributes.ReadNumber(id, Db1TaskAttributeReader.Field.ActualProductionRate),
                ActualCompletedWorkload = attributes.ReadNumber(id, Db1TaskAttributeReader.Field.ActualCompletedWorkload),
                PlannedPartsWorkHours = attributes.ReadNumber(id, Db1TaskAttributeReader.Field.PlannedPartsWorkHours),
                ActualPartsWorkHours = attributes.ReadNumber(id, Db1TaskAttributeReader.Field.ActualPartsWorkHours),
                PlannedPartsWorkload = attributes.ReadNumber(id, Db1TaskAttributeReader.Field.PlannedPartsWorkload),
                CompletedPartsWorkload = attributes.ReadNumber(id, Db1TaskAttributeReader.Field.CompletedPartsWorkload),
                Description = taskText.GetValueOrDefault(Bytes.I32(body, DescriptionOffset)),
                Url = taskText.GetValueOrDefault(Bytes.I32(body, UrlOffset)),
                IsCritical = ReadFlag(body, 268),
                IsLocal = ReadFlag(body, 272),
                ContractorCode = attributes.ReadText(id, Db1TaskAttributeReader.Field.ContractorCode),
                ContractorName = attributes.ReadText(id, Db1TaskAttributeReader.Field.ContractorName),
                ScheduleRowIndex = ReadRowIndex(attributes.ReadNumber(id, Db1TaskAttributeReader.Field.ScheduleRowIndex)),
            });
        }
        return result.AsReadOnly();
    }

    internal static TableRow? FindTask(ILookup<int, TableRow> tasks, int id) =>
        TableRowIndex.FindUnique(tasks, id) is { } row && Bytes.I32(row.Body.Span, 4) == TaskType ? row : null;

    private static int? ReadRowIndex(double? value) =>
        value is double number && number >= 0 && number <= int.MaxValue && number == Math.Truncate(number)
            ? (int)number : null;

    private static bool? ReadTextFlag(string? value) => bool.TryParse(value, out bool flag) ? flag : null;

    private static IReadOnlyList<Db1TaskExternalId> ReadExternalIds(string? value)
    {
        if (value is null) return [];
        var entries = new List<Db1TaskExternalId>();
        var text = value.AsSpan();
        int end;
        while ((end = text.IndexOf(';')) >= 0)
        {
            var entry = text[..end];
            int separator = entry.IndexOf(':');
            if (separator > 0 && separator < entry.Length - 1)
                entries.Add(new Db1TaskExternalId(entry[..separator].ToString(), entry[(separator + 1)..].ToString()));
            text = text[(end + 1)..];
        }
        return entries.AsReadOnly();
    }

    private static Dictionary<int, string> ReadTaskText(IReadOnlyList<TableSection> sections, ILookup<int, TableRow> tasks)
    {
        var ids = new HashSet<int>();
        foreach (var group in tasks)
        {
            if (FindTask(tasks, group.Key) is not { } row) continue;
            var body = row.Body.Span;
            int description = Bytes.I32(body, DescriptionOffset);
            int url = Bytes.I32(body, UrlOffset);
            if (description > 0) ids.Add(description);
            if (url > 0) ids.Add(url);
        }
        return ids.Count == 0 ? [] : new StringPoolReader(sections).ReadReferencedTextValues(ids);
    }

    private static bool? ReadFlag(ReadOnlySpan<byte> body, int offset) => Bytes.I32(body, offset) switch
    {
        0 => false,
        1 => true,
        _ => null,
    };

    private static double? ReadAmount(ReadOnlySpan<byte> body, int offset)
    {
        double value = Bytes.F64(body, offset);
        return double.IsFinite(value) ? value : null;
    }

    private static Dictionary<int, TableRow> ReadScenarioRows(IReadOnlyList<TableSection> sections, List<TableRow> relations)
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

    private static string? ReadScenarioName(ReadOnlySpan<byte> payload, TableRow row)
    {
        const int offset = 4;
        int capacity = row.Body.Length == HierarchyObjectSize ? LegacyScenarioNameWidth : ExtendedScenarioNameWidth;
        int width = row.Body.Span.Slice(offset, capacity).IndexOf((byte)0);
        return width > 0 ? Bytes.Text(payload, row.Offset + 1 + offset, width, row.TextEncoding, row.Text?.CodePage) : null;
    }

    private static DateTimeOffset? ReadDate(ReadOnlySpan<byte> body, int at)
    {
        uint seconds = Bytes.U32(body, at);
        return seconds == 0 ? null : DateTimeOffset.FromUnixTimeSeconds(seconds);
    }
}
