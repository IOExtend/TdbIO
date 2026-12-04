namespace TdbIO;

/// <summary>A saved revision of a reference model.</summary>
/// <param name="Row">The original table 123 row, including its marker and transaction bounds.</param>
/// <param name="Id">The saved revision identifier.</param>
/// <param name="ReferenceModelId">The reference model whose saved revision list contains this record.</param>
/// <param name="Hash">The revision hash text as stored.</param>
/// <param name="IsCurrentRevision">True if this entry uniquely matches the reference model's current revision hash.</param>
public readonly record struct Db1ReferenceModelRevision(TableRow Row, int Id, int ReferenceModelId, string Hash,
    bool IsCurrentRevision);
