namespace TdbIO;

/// <summary>A saved table row matched by the time reference in a table 132 event.</summary>
/// <param name="TableKey">The table key of the matched row.</param>
/// <param name="Row">The original row, including its marker and transaction bounds.</param>
public readonly record struct Db1ModificationTimeReference(int TableKey, TableRow Row);
