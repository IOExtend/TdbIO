namespace TdbIO;

/// <summary>The timing constraint between two saved planning tasks. Unrecognized values retain their stored code.</summary>
public enum Db1TaskDependencyType
{
    /// <summary>The secondary task's finish depends on the primary task's finish.</summary>
    FinishToFinish = 0,
    /// <summary>The secondary task's start depends on the primary task's finish.</summary>
    FinishToStart = 1,
    /// <summary>The secondary task's finish depends on the primary task's start.</summary>
    StartToFinish = 2,
    /// <summary>The secondary task's start depends on the primary task's start.</summary>
    StartToStart = 3,
}

/// <summary>A saved dependency between planning tasks.</summary>
/// <param name="Row">The original table 88 row, including its transaction bounds.</param>
/// <param name="Id">The saved dependency identifier.</param>
/// <param name="ObjectGuid">The dependency GUID when its table 1 object resolves uniquely.</param>
/// <param name="PrimaryTaskId">The stored identifier of the primary task.</param>
/// <param name="SecondaryTaskId">The stored identifier of the secondary task.</param>
/// <param name="Type">The timing constraint.</param>
/// <param name="LagHours">The signed lag in whole hours. Negative values represent a lead.</param>
/// <param name="IsLocal">True when the dependency has the saved locality flag.</param>
public readonly record struct Db1TaskDependency(TableRow Row, int Id, Guid? ObjectGuid,
    int PrimaryTaskId, int SecondaryTaskId, Db1TaskDependencyType Type, int LagHours, bool IsLocal);
