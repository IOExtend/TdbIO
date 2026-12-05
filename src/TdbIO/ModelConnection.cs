namespace TdbIO;

/// <summary>A type-3, subtype-0 connection with an active table 6 record.</summary>
public sealed class ModelConnection : ModelObject
{
    internal const int TypeCode = 3;
    internal const int TableKey = 6;
    internal const int RowSize = 104;

    internal ModelConnection(ObjectRow row, int phase, int number, IReadOnlyDictionary<string, string>? stringAttributes,
        IReadOnlyDictionary<string, double>? numericAttributes)
        : base(row.Id, row.Guid, row.Type, row.Subtype, phase, row.ParentId > 0 ? row.ParentId : null,
            row.AssemblyId > 0 ? row.AssemblyId : null, stringAttributes, numericAttributes)
    {
        Number = number;
    }

    /// <summary>The stored component number. Negative values are preserved.</summary>
    public int Number { get; }
}
