namespace TdbIO;

/// <summary>Tasks in one saved scenario and their resolved hierarchy.</summary>
public sealed class Db1TaskHierarchy
{
    private readonly IReadOnlyDictionary<int, IReadOnlyList<Db1Task>> _children;

    internal Db1TaskHierarchy(int? scenarioId, IReadOnlyList<Db1Task> tasks, IReadOnlyList<Db1Task> roots,
        IReadOnlyDictionary<int, IReadOnlyList<Db1Task>> children, int omittedLinkCount)
    {
        ScenarioId = scenarioId;
        Tasks = tasks;
        Roots = roots;
        _children = children;
        OmittedLinkCount = omittedLinkCount;
    }

    /// <summary>The saved scenario identifier, or null for unassigned tasks.</summary>
    public int? ScenarioId { get; }

    /// <summary>All tasks in this group in native row order.</summary>
    public IReadOnlyList<Db1Task> Tasks { get; }

    /// <summary>The resolved root tasks in schedule order.</summary>
    public IReadOnlyList<Db1Task> Roots { get; }

    /// <summary>The number of saved child-task links omitted from the resolved hierarchy.</summary>
    public int OmittedLinkCount { get; }

    /// <summary>Returns resolved children in schedule order, or an empty list for a leaf or unknown identifier.</summary>
    /// <param name="taskId">The saved task identifier within this scenario.</param>
    public IReadOnlyList<Db1Task> GetChildren(int taskId) => _children.GetValueOrDefault(taskId) ?? [];

    internal static Db1TaskHierarchy Resolve(int? scenarioId, Db1Task[] tasks, (int Parent, int Child)[] links)
    {
        var byId = tasks.ToDictionary(task => task.Id);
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
