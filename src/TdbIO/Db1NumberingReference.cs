namespace TdbIO;

/// <summary>A saved object numbering association and the referenced active numbering row, when unique.</summary>
/// <param name="Row">The original table 105 row, including its marker and transaction bounds.</param>
/// <param name="Association">The three decoded values from the association body.</param>
/// <param name="ActiveEntryTableKey">The table key of the resolved active row: 94, 95 or 96.</param>
/// <param name="ActiveEntryRow">The unique active row with the referenced identifier, or null.</param>
/// <remarks>The resolved entry comes from the current snapshot even when the association is superseded.</remarks>
public readonly record struct Db1NumberingReference(TableRow Row, ObjectNumberingRow Association,
    int? ActiveEntryTableKey, TableRow? ActiveEntryRow);
