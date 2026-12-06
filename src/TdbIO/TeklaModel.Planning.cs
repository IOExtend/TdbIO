using TdbIO.Internal;

namespace TdbIO;

public sealed partial class TeklaModel
{
    /// <summary>Reads the saved planned and actual dates on objects directly assigned to a task.</summary>
    /// <param name="taskId">The saved task identifier.</param>
    /// <param name="workTypes">The work type catalog for this model.</param>
    /// <returns>Objects with at least one date, in first assignment order. Child tasks are excluded.</returns>
    /// <remarks>Uses the attribute names configured by the task's saved work type code.
    /// Missing, unsupported or conflicting values produce null dates. Dates are not calculated.</remarks>
    public IReadOnlyList<Db1TaskObjectDates> GetTaskObjectDates(int taskId, TaskWorkTypeCatalog workTypes)
    {
        ArgumentNullException.ThrowIfNull(workTypes);
        var task = Tasks.FirstOrDefault(task => task.Id == taskId);
        if (task is null || workTypes.FindByCode(task.WorkTypeCode) is not { } workType) return [];

        var taskIds = Tasks.Select(task => task.Id).ToHashSet();
        var result = new List<Db1TaskObjectDates>();
        foreach (int objectId in task.MemberIds.Distinct())
        {
            if (taskIds.Contains(objectId)) continue;
            var references = GetAttributeReferences(objectId);
            var plannedStart = ReadTaskObjectDate(references, workType.PlannedStartAttribute);
            var plannedEnd = ReadTaskObjectDate(references, workType.PlannedEndAttribute);
            var actualStart = ReadTaskObjectDate(references, workType.ActualStartAttribute);
            var actualEnd = ReadTaskObjectDate(references, workType.ActualEndAttribute);
            if (plannedStart.HasValue || plannedEnd.HasValue || actualStart.HasValue || actualEnd.HasValue)
                result.Add(new(objectId, plannedStart, plannedEnd, actualStart, actualEnd));
        }
        return result.AsReadOnly();
    }

    private static DateTimeOffset? ReadTaskObjectDate(IEnumerable<Db1AttributeReference> references, string? name)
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
}
