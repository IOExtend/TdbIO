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
}
