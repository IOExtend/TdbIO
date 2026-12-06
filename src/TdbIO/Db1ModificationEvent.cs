namespace TdbIO;

/// <summary>A saved table 132 event and its resolved row references, when available.</summary>
/// <param name="Row">The original event row and its transaction bounds.</param>
/// <param name="Modification">The decoded table 132 body.</param>
/// <param name="ObjectRow">The unique table 1 row with the saved object ID and the same marker, when available.</param>
/// <param name="DependencyTableKey">The table number of the resolved dependency, when available.</param>
/// <param name="DependencyRow">The resolved event or attribute row, when available.</param>
public readonly record struct Db1ModificationEvent(TableRow Row, ObjectModificationRow Modification,
    TableRow? ObjectRow, int? DependencyTableKey, TableRow? DependencyRow)
{
    private readonly IReadOnlyList<TableRow>? _groupedDependencyRows;

    /// <summary>The supported row from a keyed table matched by the stored time reference, when it resolves uniquely.</summary>
    public Db1ModificationTimeReference? TimeReference { get; internal init; }

    /// <summary>The phase definition row in an unkeyed section matched by a code 98 event's stored time reference.</summary>
    public TableRow? PhaseDefinitionTimeReference { get; internal init; }

    /// <summary>The phase definition written during the confirmed code 98 update, when it resolves uniquely.</summary>
    public TableRow? UpdatedPhaseDefinitionRow { get; internal init; }

    /// <summary>The table 16 pour assignment row updated for this code 4 event, when it resolves uniquely.</summary>
    public TableRow? UpdatedPourAssignmentRow { get; internal init; }

    /// <summary>The table 47 axes written immediately before the resolved reference model placement update.</summary>
    public TableRow? UpdatedReferenceModelAxesRow { get; internal init; }

    /// <summary>Reads the stored reference model row matched by this event's time reference.</summary>
    /// <returns>The decoded table 55 row when resolved, otherwise null.</returns>
    /// <exception cref="InvalidDataException">A stored text field or base point GUID is invalid.</exception>
    public ReferenceModelRow? ReadUpdatedReferenceModel() =>
        TimeReference is { TableKey: ReferenceModelRow.TableKey } reference ? reference.Row.AsReferenceModel() : null;

    /// <summary>The matching table 10000212 rows for a code 54 event, in file order.</summary>
    public IReadOnlyList<TableRow> GroupedDependencyRows
    {
        get => _groupedDependencyRows ?? [];
        internal init => _groupedDependencyRows = value;
    }

    /// <summary>Compares the event, its resolved references and any grouped rows.</summary>
    public bool Equals(Db1ModificationEvent other) =>
        Row == other.Row && Modification == other.Modification && ObjectRow == other.ObjectRow &&
        DependencyTableKey == other.DependencyTableKey && DependencyRow == other.DependencyRow &&
        TimeReference == other.TimeReference && UpdatedPourAssignmentRow == other.UpdatedPourAssignmentRow &&
        PhaseDefinitionTimeReference == other.PhaseDefinitionTimeReference &&
        UpdatedPhaseDefinitionRow == other.UpdatedPhaseDefinitionRow &&
        UpdatedReferenceModelAxesRow == other.UpdatedReferenceModelAxesRow &&
        GroupedDependencyRows.SequenceEqual(other.GroupedDependencyRows);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Row, Modification, ObjectRow, DependencyTableKey, DependencyRow,
        TimeReference, UpdatedPourAssignmentRow, (PhaseDefinitionTimeReference, UpdatedPhaseDefinitionRow, UpdatedReferenceModelAxesRow));
}
