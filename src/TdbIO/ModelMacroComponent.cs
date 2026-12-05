namespace TdbIO;

/// <summary>A type-4, subtype-0 object with a recognized macro component record in table 37.</summary>
public sealed class ModelMacroComponent : ModelObject
{
    internal const int TypeCode = 4;
    internal const int TableKey = 37;
    internal const int RowSize = 36;

    internal ModelMacroComponent(ObjectRow row, int phase, int code, int field20,
        IReadOnlyDictionary<string, string>? stringAttributes, IReadOnlyDictionary<string, double>? numericAttributes)
        : base(row.Id, row.Guid, row.Type, row.Subtype, phase, row.ParentId > 0 ? row.ParentId : null,
            row.AssemblyId > 0 ? row.AssemblyId : null, stringAttributes, numericAttributes)
    {
        StoredComponentCode = code;
        Field20 = field20;
    }

    /// <summary>The positive component code stored at byte 16 of the table 37 row.</summary>
    public int StoredComponentCode { get; }

    /// <summary>The stored value at byte 20. The recognized macro layouts contain 896 or 897.</summary>
    public int Field20 { get; }

    /// <summary>The distinct positive input identifiers from active table 32 relation rows, in file order.</summary>
    public IReadOnlyList<int> InputObjectIds { get; internal set; } = [];

    /// <summary>The input objects found in the model, in the same order as their saved references.</summary>
    public IReadOnlyList<ModelObject> InputObjects { get; internal set; } = [];

    /// <summary>The unique active table 3 record for the macro component, when present.</summary>
    public CoordsysRow? StoredCoordinateSystem { get; internal set; }

    /// <summary>The stored directions from the active table 47 row referenced by the coordinate system, when unique.</summary>
    public CoordsysAxesRow? StoredCoordinateAxes { get; internal set; }
}
