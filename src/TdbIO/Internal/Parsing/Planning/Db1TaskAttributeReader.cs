namespace TdbIO.Internal;

internal sealed class Db1TaskAttributeReader
{
    internal enum Field
    {
        WorkTypeCode,
        WorkTypeName,
        ContractorCode,
        ContractorName,
        ScenarioName,
        ActivityCode,
        ExternalIdText,
        TrackingMode,
        LegacyAutomaticCompletion,
        HasFixedScheduleEnd,
        IsScheduleLocked,
        DependencyBehavior,
        WorkQuantity,
        PlannedProductionRate,
        PlannedWorkDuration,
        ActualProductionRate,
        ActualCompletedWorkload,
        PlannedPartsWorkHours,
        ActualPartsWorkHours,
        PlannedPartsWorkload,
        CompletedPartsWorkload,
        ScheduleRowIndex,
    }

    private readonly Dictionary<(int, Field), string?> _text = new();
    private readonly Dictionary<(int, Field), double?> _numbers = new();

    internal string? ReadText(int taskId, Field field) => _text.GetValueOrDefault((taskId, field));
    internal double? ReadNumber(int taskId, Field field) => _numbers.GetValueOrDefault((taskId, field));

    internal static DateTimeOffset? ReadObjectDate(IEnumerable<Db1AttributeReference> references, string? name)
    {
        if (name is null) return null;
        double? seconds = null;
        foreach (var reference in references)
        {
            if (reference.TableKey != NumAttrRow.TableKey || !string.Equals(reference.Name, name, StringComparison.Ordinal))
                continue;
            if (reference.ValueRow is not { } row) return null;

            var body = row.Body.Span;
            double value = Bytes.F64(body, 8);
            if (Bytes.I32(body, 4) != 0 || value is not (> 0 and <= uint.MaxValue) || value != Math.Truncate(value))
                return null;
            if (seconds.HasValue && seconds != value) return null;
            seconds = value;
        }
        return seconds is double stored ? DateTimeOffset.FromUnixTimeSeconds((long)stored) : null;
    }

    internal static Db1TaskAttributeReader Read(ReadOnlySpan<byte> payload, IReadOnlyList<TableSection> sections,
        ILookup<int, TableRow> tasks)
    {
        var reader = new Db1TaskAttributeReader();
        foreach (var (rows, taskIds) in ReadAssignments(sections, tasks,
                     StrAttrRow.TableKey, StrAttrRow.ExpectedRowSize, StrAttrAttrRow.TableKey, StrAttrAttrRow.ExpectedRowSize))
        {
            bool ambiguous = rows.Skip(1).Any();
            foreach (var row in rows)
            {
                var body = row.Body.Span;
                if (Bytes.I32(body, 4) != 2) continue;
                var name = body.Slice(8, 21);
                Field? field = name.StartsWith("TASK_WORKTYPE\0"u8) ? Field.WorkTypeCode
                    : name.StartsWith("TASKTYPE_UDANAME\0"u8) ? Field.WorkTypeName
                    : name.StartsWith("TASK_CONTRACTOR\0"u8) ? Field.ContractorCode
                    : name.StartsWith("CONTRACTOR_UDANAME\0"u8) ? Field.ContractorName
                    : name.StartsWith("SCENARIO_UDANAME\0"u8) ? Field.ScenarioName
                    : name.StartsWith("TM_ACTIVITYCODE\0"u8) ? Field.ActivityCode
                    : name.StartsWith("EXTERNAL_IDS\0"u8) ? Field.ExternalIdText
                    : name.StartsWith("TRACKING_MODE\0"u8) ? Field.TrackingMode
                    : name.StartsWith("TM_PERCENT_AUTO\0"u8) ? Field.LegacyAutomaticCompletion
                    : name.StartsWith("SCHEDULING_MODE\0"u8) ? Field.HasFixedScheduleEnd
                    : name.StartsWith("TASK_IS_LOCKED\0"u8) ? Field.IsScheduleLocked : null;
                if (field is not { } textField || (ambiguous && textField == Field.WorkTypeCode)) continue;

                string? value = ambiguous ? null
                    : Bytes.Text(payload, row.Offset + 1 + 29, 81, row.TextEncoding, row.Text?.CodePage);
                if (ambiguous || !string.IsNullOrEmpty(value))
                    Record(reader._text, taskIds, textField, value);
            }
        }

        foreach (var (rows, taskIds) in ReadAssignments(sections, tasks,
                     NumAttrRow.TableKey, NumAttrRow.ExpectedRowSize, NumAttrAttrRow.TableKey, NumAttrAttrRow.ExpectedRowSize))
        {
            bool ambiguous = rows.Skip(1).Any();
            foreach (var row in rows)
            {
                var body = row.Body.Span;
                var name = body.Slice(16, 21);
                Field? field = Bytes.I32(body, 4) switch
                {
                    0 when name.StartsWith("TaskRowIndex\0"u8) => Field.ScheduleRowIndex,
                    0 when name.StartsWith("DEP_BEHAVIOUR\0"u8) => Field.DependencyBehavior,
                    1 when name.StartsWith("QUANTITY\0"u8) => Field.WorkQuantity,
                    1 when name.StartsWith("CONSUMPTION_RATE\0"u8) => Field.PlannedProductionRate,
                    1 when name.StartsWith("PLAN_WORK\0"u8) => Field.PlannedWorkDuration,
                    1 when name.StartsWith("ACT_CONSUMP_RATE\0"u8) => Field.ActualProductionRate,
                    1 when name.StartsWith("AC_COMP_WORKLOAD\0"u8) => Field.ActualCompletedWorkload,
                    1 when name.StartsWith("PLAN_P_WORK\0"u8) => Field.PlannedPartsWorkHours,
                    1 when name.StartsWith("ACT_P_WORK\0"u8) => Field.ActualPartsWorkHours,
                    1 when name.StartsWith("PLAN_P_WORKLOAD\0"u8) => Field.PlannedPartsWorkload,
                    1 when name.StartsWith("ACT_P_WORKLOAD\0"u8) => Field.CompletedPartsWorkload,
                    _ => null,
                };
                if (field is not { } numberField) continue;

                double value = Bytes.F64(body, 8);
                Record(reader._numbers, taskIds, numberField, !ambiguous && double.IsFinite(value) ? value : null);
            }
        }
        return reader;
    }

    private static IEnumerable<(IGrouping<int, TableRow> Rows, IEnumerable<int> TaskIds)> ReadAssignments(IReadOnlyList<TableSection> sections,
        ILookup<int, TableRow> tasks, int linkKey, int linkSize, int valueKey, int valueSize)
    {
        var links = sections.Where(section => section.Key == linkKey && section.RowSize == linkSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && Bytes.I32(row.Body.Span, 0) > 0)
            .Select(row => (TaskId: Bytes.I32(row.Body.Span, 8), ValueId: Bytes.I32(row.Body.Span, 4)))
            .Where(link => link.ValueId > 0 && Db1TaskReader.FindTask(tasks, link.TaskId) is not null)
            .ToLookup(link => link.ValueId, link => link.TaskId);
        if (links.Count == 0) yield break;
        var values = sections.Where(section => section.Key == valueKey && section.RowSize == valueSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && links.Contains(Bytes.I32(row.Body.Span, 0)))
            .ToLookup(row => Bytes.I32(row.Body.Span, 0));
        foreach (var group in values)
            yield return (group, links[group.Key]);
    }

    private static void Record<T>(Dictionary<(int, Field), T> values, IEnumerable<int> taskIds, Field field, T value)
    {
        foreach (int taskId in taskIds)
        {
            var key = (taskId, field);
            if (!values.TryAdd(key, value) && !EqualityComparer<T>.Default.Equals(values[key], value))
                values[key] = default!;
        }
    }
}
