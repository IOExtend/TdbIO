using TdbIO.Internal;

namespace TdbIO;

public sealed partial class TeklaModel
{
    /// <summary>Resolves the saved task hierarchy independently for each selected scenario.</summary>
    /// <param name="scenarioId">A saved scenario identifier, zero for unassigned tasks, or null for all groups.</param>
    /// <returns>Nonempty groups in the order in which their first saved tasks appear.</returns>
    /// <remarks>
    /// Cross-scenario, self and ambiguous parent links are omitted. A cycle is opened at the first
    /// task reached in native row order. Within a sibling group, saved row indices determine order
    /// when all indices are present and distinct. Otherwise the original group order is retained.
    /// </remarks>
    public IReadOnlyList<Db1TaskHierarchy> ResolveTaskHierarchies(int? scenarioId = null)
    {
        var tasks = scenarioId.HasValue
            ? Tasks.Where(task => task.ScenarioId.GetValueOrDefault() == scenarioId.Value)
            : Tasks;
        return Array.AsReadOnly(tasks.GroupBy(task => task.ScenarioId).Select(group =>
        {
            var groupTasks = group.ToArray();
            var links = groupTasks.SelectMany(parent => GetTaskMembers(parent.Id).ChildTaskIds
                .Select(child => (Parent: parent.Id, Child: child))).ToArray();
            return Db1TaskHierarchy.Resolve(group.Key, groupTasks, links);
        }).ToArray());
    }

    /// <summary>Separates the saved members of a task into child tasks and object assignments.</summary>
    /// <param name="taskId">The saved task identifier.</param>
    /// <returns>Distinct identifiers in first assignment order within each list, or empty lists for an unknown task.</returns>
    /// <remarks>Active task identifiers are classified as child tasks across scenarios. Other
    /// identifiers are kept as object assignments, including unresolved objects.</remarks>
    public (IReadOnlyList<int> ChildTaskIds, IReadOnlyList<int> AssignedObjectIds) GetTaskMembers(int taskId)
    {
        var tasks = _tasksById.Value;
        if (!tasks.TryGetValue(taskId, out var task) || task.MemberIds.Count == 0) return ([], []);

        var children = new List<int>();
        var objects = new List<int>();
        foreach (int memberId in task.MemberIds.Distinct())
        {
            if (tasks.ContainsKey(memberId)) children.Add(memberId);
            else objects.Add(memberId);
        }
        return (children.AsReadOnly(), objects.AsReadOnly());
    }

    /// <summary>Reads the saved planned and actual dates on objects directly assigned to a task.</summary>
    /// <param name="taskId">The saved task identifier.</param>
    /// <param name="workTypes">The work type catalog for this model.</param>
    /// <returns>Objects with at least one date, in first assignment order. Child tasks are excluded.</returns>
    /// <remarks>Uses the attribute names configured by the task's saved work type code.
    /// Missing, unsupported or conflicting values produce null dates. Dates are not calculated.</remarks>
    public IReadOnlyList<Db1TaskObjectDates> GetTaskObjectDates(int taskId, TaskWorkTypeCatalog workTypes)
    {
        ArgumentNullException.ThrowIfNull(workTypes);
        if (!_tasksById.Value.TryGetValue(taskId, out var task) ||
            workTypes.FindByCode(task.WorkTypeCode) is not { } workType) return [];

        var result = new List<Db1TaskObjectDates>();
        foreach (int objectId in GetTaskMembers(taskId).AssignedObjectIds)
        {
            var references = GetAttributeReferences(objectId);
            var plannedStart = Db1TaskAttributeReader.ReadObjectDate(references, workType.PlannedStartAttribute);
            var plannedEnd = Db1TaskAttributeReader.ReadObjectDate(references, workType.PlannedEndAttribute);
            var actualStart = Db1TaskAttributeReader.ReadObjectDate(references, workType.ActualStartAttribute);
            var actualEnd = Db1TaskAttributeReader.ReadObjectDate(references, workType.ActualEndAttribute);
            if (plannedStart.HasValue || plannedEnd.HasValue || actualStart.HasValue || actualEnd.HasValue)
                result.Add(new(objectId, plannedStart, plannedEnd, actualStart, actualEnd));
        }
        return result.AsReadOnly();
    }
}
