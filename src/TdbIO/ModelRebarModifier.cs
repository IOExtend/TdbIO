namespace TdbIO;

/// <summary>A stored RebarSet end detail modifier or splitter.</summary>
public sealed class ModelRebarModifier : ModelObject
{
    internal const int TypeCode = 96;
    internal const int EndDetailSubtype = 1;
    internal const int SplitterSubtype = 3;

    internal ModelRebarModifier(ObjectRow row, int phase,
        IReadOnlyDictionary<string, string>? stringAttributes, IReadOnlyDictionary<string, double>? numericAttributes)
        : base(row.Id, row.Guid, row.Type, row.Subtype, phase, row.ParentId > 0 ? row.ParentId : null,
            row.AssemblyId > 0 ? row.AssemblyId : null, stringAttributes, numericAttributes)
    {
    }

    /// <summary>The stored table 36 point list identifier, when present.</summary>
    public int? PointListId { get; internal set; }

    /// <summary>The stored points in the modifier's coordinate system, in file order.</summary>
    public IReadOnlyList<GeometryListPoint> StoredPoints { get; internal set; } = [];

    /// <summary>The modifier's stored origin and normalized axes, when available.</summary>
    public ModelReinforcementFrame? StoredFrame { get; internal set; }

    /// <summary>The endpoints of a supported straight modifier in model millimetres. Empty if unresolved.</summary>
    public IReadOnlyList<ModelVector3D> ModelLine { get; internal set; } = [];
}
