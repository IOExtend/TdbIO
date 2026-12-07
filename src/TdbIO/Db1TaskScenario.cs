namespace TdbIO;

/// <summary>A saved Task Manager scenario, including scenarios without tasks.</summary>
/// <param name="Row">The original hierarchy object row from table 92.</param>
/// <param name="Id">The saved scenario identifier.</param>
/// <param name="Name">The saved name when available.</param>
/// <param name="TaskIds">The active directly linked task IDs, once each in first relation order.</param>
public sealed record Db1TaskScenario(TableRow Row, int Id, string? Name, IReadOnlyList<int> TaskIds);
