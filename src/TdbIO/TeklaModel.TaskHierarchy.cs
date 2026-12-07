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
        return Array.AsReadOnly(tasks.GroupBy(task => task.ScenarioId)
            .Select(group => ResolveTaskHierarchy(group.Key, group.ToArray())).ToArray());
    }

    private Db1TaskHierarchy ResolveTaskHierarchy(int? scenarioId, Db1Task[] tasks)
    {
        var byId = tasks.ToDictionary(task => task.Id);
        var links = tasks.SelectMany(parent => GetTaskMembers(parent.Id).ChildTaskIds
            .Select(child => (Parent: parent.Id, Child: child))).ToArray();
        var parents = links.Where(link => link.Parent != link.Child && byId.ContainsKey(link.Child))
            .GroupBy(link => link.Child).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().Parent);
        var candidates = links.Where(link => parents.TryGetValue(link.Child, out int parent) && parent == link.Parent)
            .ToLookup(link => link.Parent, link => byId[link.Child]);
        var roots = new List<Db1Task>();
        var children = new Dictionary<int, IReadOnlyList<Db1Task>>();
        var visited = new HashSet<int>();
        var pending = new Queue<Db1Task>();
        int omitted = links.Length;

        foreach (var root in InTaskScheduleOrder(tasks.Where(task => !parents.ContainsKey(task.Id))))
            AddRoot(root);
        foreach (var task in tasks)
            if (!visited.Contains(task.Id))
                AddRoot(task);
        return new Db1TaskHierarchy(scenarioId, Array.AsReadOnly(tasks), roots.AsReadOnly(), children, omitted);

        void AddRoot(Db1Task root)
        {
            roots.Add(root);
            visited.Add(root.Id);
            pending.Enqueue(root);
            while (pending.TryDequeue(out var task))
            {
                var accepted = InTaskScheduleOrder(candidates[task.Id]).Where(child => visited.Add(child.Id)).ToArray();
                if (accepted.Length == 0) continue;
                omitted -= accepted.Length;
                children.Add(task.Id, Array.AsReadOnly(accepted));
                foreach (var child in accepted)
                    pending.Enqueue(child);
            }
        }
    }

    private static IEnumerable<Db1Task> InTaskScheduleOrder(IEnumerable<Db1Task> tasks)
    {
        var siblings = tasks.ToArray();
        if (siblings.Length < 2) return siblings;

        var indices = new HashSet<int>();
        foreach (var task in siblings)
            if (task.ScheduleRowIndex is not int index || !indices.Add(index))
                return siblings;

        return siblings.OrderBy(task => task.ScheduleRowIndex);
    }
}
