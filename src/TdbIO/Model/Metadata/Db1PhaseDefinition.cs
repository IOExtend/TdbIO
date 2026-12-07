namespace TdbIO;

/// <summary>A saved phase definition in an unkeyed section of a model database.</summary>
/// <param name="Row">The original row, including its marker and transaction bounds.</param>
/// <param name="Id">The identifier of the definition used by the modification journal.</param>
/// <param name="PhaseNumber">The number used by table 141 object phase assignments.</param>
/// <param name="Name">The stored phase name.</param>
public readonly record struct Db1PhaseDefinition(TableRow Row, int Id, int PhaseNumber, string Name)
{
    /// <summary>The saved COMMENT attribute of the active phase, when the association and value resolve uniquely.</summary>
    public string? Comment { get; internal init; }
}
