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

    /// <summary>The table 52 hook value block referenced by the end detail modifier, when present.</summary>
    public int? EndDetailHookSettingsId { get; internal set; }

    /// <summary>The stored hook values of an end detail modifier, when the value block is resolved.</summary>
    public RebarEndDetailHookSettings? StoredEndDetailHookSettings { get; internal set; }
    internal bool HasSupportedHookLayout { get; set; }

    /// <summary>The table 121 settings identifier recorded by the splitter, when present.</summary>
    public int? SplitterSettingsId { get; internal set; }

    /// <summary>The settings decoded from the unique active table 121 row, when available.</summary>
    public RebarSplitterSettings? StoredSplitterSettings { get; internal set; }
}

/// <summary>The hook dimensions stored by a RebarSet end detail modifier.</summary>
/// <param name="AngleDegrees">The hook angle in degrees, when set.</param>
/// <param name="InnerRadius">The inner bend radius in millimetres, when set.</param>
/// <param name="StraightLength">The straight length of the hook in millimetres, when set.</param>
/// <param name="Field48">The optional raw scalar at byte 48 of the value block.</param>
public readonly record struct RebarEndDetailHookSettings(
    double? AngleDegrees, double? InnerRadius, double? StraightLength, double? Field48);

/// <summary>The stored lap and stagger fields of a RebarSet splitter.</summary>
/// <param name="LapLength">The stored lap length in millimetres.</param>
/// <param name="LapSideCode">The stored code for the side of the split that receives the lap.</param>
/// <param name="StaggerTypeCode">The stored code for the stagger mode.</param>
/// <param name="StaggerOffset">The stored stagger distance in millimetres, including when staggering is disabled.</param>
public readonly record struct RebarSplitterSettings(
    double LapLength, int LapSideCode, int StaggerTypeCode, double StaggerOffset);
