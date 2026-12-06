namespace TdbIO;

/// <summary>A saved construction planning task.</summary>
/// <param name="Row">The original table 87 row, including its transaction bounds.</param>
/// <param name="Id">The saved task object identifier.</param>
/// <param name="Name">The saved task name.</param>
/// <param name="PlannedStart">The saved planned start, or null when unset.</param>
/// <param name="PlannedEnd">The saved planned end, or null when unset.</param>
/// <param name="ActualStart">The saved actual start, or null when unset.</param>
/// <param name="ActualEnd">The saved actual end, or null when unset.</param>
/// <param name="ScenarioId">The saved scenario identifier when its link resolves uniquely.</param>
/// <param name="MemberIds">The directly assigned object identifiers, including child tasks, in relation order.</param>
public sealed record Db1Task(TableRow Row, int Id, string Name, DateTimeOffset? PlannedStart,
    DateTimeOffset? PlannedEnd, DateTimeOffset? ActualStart, DateTimeOffset? ActualEnd, int? ScenarioId,
    IReadOnlyList<int> MemberIds)
{
    /// <summary>The saved scenario name when available.</summary>
    public string? ScenarioName { get; internal init; }

    /// <summary>The saved completion percentage from zero to one hundred, or null when outside the supported range.</summary>
    public int? CompletionPercentage { get; internal init; }

    /// <summary>The saved task manager work type code when the assignment resolves uniquely.</summary>
    public string? WorkTypeCode { get; internal init; }

    /// <summary>The saved task manager work type name, when present.</summary>
    public string? WorkTypeName { get; internal init; }

    /// <summary>The native planned work amount stored on the task row.</summary>
    public double? PlannedWorkAmount { get; internal init; }

    /// <summary>The native actual work amount stored on the task row.</summary>
    public double? ActualWorkAmount { get; internal init; }

    /// <summary>The task manager's saved total work quantity, when present.</summary>
    public double? WorkQuantity { get; internal init; }

    /// <summary>The planned production rate saved on the task, when present.</summary>
    public double? PlannedProductionRate { get; internal init; }

    /// <summary>The native planned work duration saved by the task manager, when present.</summary>
    public double? PlannedWorkDuration { get; internal init; }

    /// <summary>The saved actual production rate in the work type's units per hour.</summary>
    public double? ActualProductionRate { get; internal init; }

    /// <summary>The saved completed workload for task-level tracking, in the work type's units.</summary>
    public double? ActualCompletedWorkload { get; internal init; }

    /// <summary>The saved sum of planned working hours across assigned objects.</summary>
    public double? PlannedPartsWorkHours { get; internal init; }

    /// <summary>The saved sum of actual working hours across assigned objects.</summary>
    public double? ActualPartsWorkHours { get; internal init; }

    /// <summary>The saved workload of assigned objects with a planned finish, in the work type's units.</summary>
    public double? PlannedPartsWorkload { get; internal init; }

    /// <summary>The saved workload of assigned objects with an actual finish, in the work type's units.</summary>
    public double? CompletedPartsWorkload { get; internal init; }

    /// <summary>The saved description, or null when its string pool identifier cannot be resolved.</summary>
    public string? Description { get; internal init; }

    /// <summary>The saved link text, or null when its string pool identifier cannot be resolved.</summary>
    public string? Url { get; internal init; }

    /// <summary>The saved criticality flag, or null when the stored value is unsupported.</summary>
    public bool? IsCritical { get; internal init; }

    /// <summary>The saved locality flag, or null when the stored value is unsupported.</summary>
    public bool? IsLocal { get; internal init; }

    /// <summary>The saved task manager contractor code when the assignment resolves uniquely.</summary>
    public string? ContractorCode { get; internal init; }

    /// <summary>The saved task manager contractor name when available.</summary>
    public string? ContractorName { get; internal init; }

    /// <summary>The zero-based row index saved by the task manager, when available.</summary>
    public int? ScheduleRowIndex { get; internal init; }
}
