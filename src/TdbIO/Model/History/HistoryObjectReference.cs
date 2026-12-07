namespace TdbIO;

/// <summary>A history action linked to the rows with its saved identity in a DB1 snapshot.</summary>
/// <param name="Action">The original action from the history database.</param>
/// <param name="ModelRows">All matching table 1 rows in DB1 file order, with their original markers and TimeIds.</param>
public readonly record struct HistoryObjectReference(HistoryObjectAction Action, IReadOnlyList<TableRow> ModelRows);
