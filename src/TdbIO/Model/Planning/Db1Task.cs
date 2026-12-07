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
    /// <summary>The Tekla task GUID when its active table 1 object resolves uniquely.</summary>
    public Guid? ObjectGuid { get; internal init; }

    /// <summary>The saved Task Manager activity code when available.</summary>
    public string? ActivityCode { get; internal init; }

    /// <summary>The saved external identifier text when available, including any incomplete entries.</summary>
    public string? ExternalIdText { get; internal init; }

    /// <summary>The complete external identifier entries in stored order.</summary>
    public IReadOnlyList<Db1TaskExternalId> ExternalIds { get; internal init; } = [];

    /// <summary>The saved scenario name when available.</summary>
    public string? ScenarioName { get; internal init; }

    /// <summary>The saved scenario name from the task's <c>SCENARIO_UDANAME</c> text attribute.</summary>
    public string? ScenarioNameAttribute { get; internal init; }

    /// <summary>The saved completion percentage from zero to one hundred, or null when outside the supported range.</summary>
    public int? CompletionPercentage { get; internal init; }

    /// <summary>The explicitly saved completion tracking mode, when recognized.</summary>
    public Db1TaskTrackingMode? TrackingMode { get; internal init; }

    /// <summary>The saved legacy flag for automatic completion tracking, when present.</summary>
    public bool? LegacyAutomaticCompletion { get; internal init; }

    /// <summary>The saved scheduling flag. True fixes both start and finish and false fixes the start only.</summary>
    public bool? HasFixedScheduleEnd { get; internal init; }

    /// <summary>The saved Task Manager lock flag, when present.</summary>
    public bool? IsScheduleLocked { get; internal init; }

    /// <summary>The saved direction of schedule changes allowed by predecessor dependencies, when recognized.</summary>
    public Db1TaskDependencyBehavior? DependencyBehavior { get; internal init; }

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

/// <summary>An identifier assigned to a task by an external scheduling system.</summary>
/// <param name="SystemCode">The saved system code, such as MSP for Microsoft Project or PP for Primavera.</param>
/// <param name="Id">The saved identifier text.</param>
public readonly record struct Db1TaskExternalId(string SystemCode, string Id);

/// <summary>The saved Task Manager completion tracking modes.</summary>
public enum Db1TaskTrackingMode
{
    /// <summary>Track using objects when linked, or at task level otherwise.</summary>
    Automatic,

    /// <summary>Track at task level.</summary>
    Manual,

    /// <summary>Track using the assigned objects.</summary>
    LinkedToObjects,
}

/// <summary>The allowed direction of dependent task rescheduling.</summary>
public enum Db1TaskDependencyBehavior
{
    /// <summary>Move the dependent task only forward.</summary>
    ForwardOnly = 0,

    /// <summary>Allow the dependent task to move forward or backward.</summary>
    ForwardAndBackward = 1,
}
