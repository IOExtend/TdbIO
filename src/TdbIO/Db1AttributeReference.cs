namespace TdbIO;

/// <summary>A saved numeric or string attribute association and its resolved name, when available.</summary>
/// <param name="Row">The original active association row.</param>
/// <param name="TableKey">The association table number: 38 for numeric or 39 for string.</param>
/// <param name="ObjectId">The stored identifier of the object holding the attribute.</param>
/// <param name="ValueId">The stored identifier of the referenced value.</param>
/// <param name="NameCode">The stored name hash as an unsigned 32-bit number.</param>
/// <param name="Name">The name from the value row or a unique known name with the same code, otherwise null.</param>
/// <param name="ValueRow">The unique active value row from table 48 or 49, or null when unavailable.</param>
public readonly record struct Db1AttributeReference(TableRow Row, int TableKey, int ObjectId, int ValueId,
    uint NameCode, string? Name, TableRow? ValueRow);
