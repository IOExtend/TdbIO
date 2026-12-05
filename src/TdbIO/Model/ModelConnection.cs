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

    /// <summary>The positive string-pool identifier for the connection name, stored at byte 12 of table 6.</summary>
    public int? NameStringId { get; internal init; }

    /// <summary>The saved component name, when its string-pool entry resolves.</summary>
    public string? Name { get; internal init; }

    /// <summary>The primary object identifier stored at byte 16 of the table 6 record, when positive.</summary>
    public int? PrimaryObjectId { get; internal init; }

    /// <summary>The resolved primary object.</summary>
    public ModelObject? PrimaryObject { get; internal set; }

    /// <summary>The first secondary object or point identifier stored at byte 20, when positive.</summary>
    public int? FirstSecondaryObjectId { get; internal init; }

    /// <summary>The resolved object for the first secondary reference.</summary>
    public ModelObject? FirstSecondaryObject { get; internal set; }

    /// <summary>The point in model millimetres when the first secondary reference resolves to a saved point.</summary>
    public ModelPoint? FirstSecondaryPoint { get; internal set; }

    /// <summary>The secondary object count stored at byte 24 of the table 6 record. A positioning point is separate.</summary>
    public int StoredSecondaryObjectCount { get; internal init; }

    /// <summary>The saved secondary object IDs in relation identifier order, excluding a positioning point.
    /// If the full list is unavailable, contains only the first listed object ID when present.</summary>
    public IReadOnlyList<int> SecondaryObjectIds { get; internal set; } = [];

    /// <summary>The secondary objects found in the model, in the order of <see cref="SecondaryObjectIds"/>.</summary>
    public IReadOnlyList<ModelObject> SecondaryObjects { get; internal set; } = [];

    /// <summary>The unique active table 3 record for the connection, when present.</summary>
    public CoordsysRow? StoredCoordinateSystem { get; internal set; }

    /// <summary>The stored directions from the active table 47 row referenced by the coordinate system, when unique.</summary>
    public CoordsysAxesRow? StoredCoordinateAxes { get; internal set; }
}
