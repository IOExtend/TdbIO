namespace TdbIO;

/// <summary>A saved table 132 event and its resolved row references, when available.</summary>
/// <param name="Row">The original event row and its transaction bounds.</param>
/// <param name="Modification">The decoded table 132 body.</param>
/// <param name="ObjectRow">The unique table 1 row with the saved object ID and the same marker, when available.</param>
/// <param name="DependencyTableKey">The table number of the resolved dependency, when available.</param>
/// <param name="DependencyRow">The resolved event or attribute row, when available.</param>
public readonly record struct Db1ModificationEvent(TableRow Row, ObjectModificationRow Modification,
    TableRow? ObjectRow, int? DependencyTableKey, TableRow? DependencyRow);
