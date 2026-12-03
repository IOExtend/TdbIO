namespace TdbIO;

/// <summary>A stored type-10247, subtype-0 object representing a group of generated reinforcement.</summary>
public sealed class ModelGeneratedReinforcementGroup : ModelObject
{
    internal const int TypeCode = 10247;

    internal ModelGeneratedReinforcementGroup(ObjectRow row, int phase,
        IReadOnlyDictionary<string, string>? stringAttributes, IReadOnlyDictionary<string, double>? numericAttributes)
        : base(row.Id, row.Guid, row.Type, row.Subtype, phase, row.ParentId > 0 ? row.ParentId : null,
            row.AssemblyId > 0 ? row.AssemblyId : null, stringAttributes, numericAttributes)
    {
    }

    /// <summary>The unique subtype-9 reinforcement linked to this group by table 16, when resolved.</summary>
    public ModelReinforcement? Source { get; internal set; }

    /// <summary>The saved extent from tables 136 and 52, when resolved.</summary>
    /// <remarks>The values use the stored coordinate frame. For a resolved source this is its local frame.</remarks>
    public ReinforcementGroupBounds? StoredBounds { get; internal set; }

    /// <summary>The distinct member identifiers from table 16 in file order, with their available details.</summary>
    public IReadOnlyList<ModelGeneratedReinforcementMember> Members { get; internal set; } = [];

    /// <summary>Resolves straight axes and their translations for the supported single-face arrangement.</summary>
    /// <returns>Axes in model millimetres, or null when the stored contour, spacing or cuts prevent resolution.</returns>
    public ModelGeneratedReinforcementAxes? ResolveStraightAxes() =>
        Internal.GeneratedReinforcementAxesReader.Read(this);

    /// <summary>Resolves individual straight axes with one supported plane cut at the lower end.</summary>
    /// <param name="modelOptions">The matching model's EnvModelOptions document with side cover and straight-bar rounding.</param>
    /// <param name="actualDiameter">The actual bar diameter in millimetres.</param>
    /// <returns>Axes in guide order and model millimetres, or null when the cut or options are unsupported.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="actualDiameter"/> is nonpositive or nonfinite.</exception>
    public IReadOnlyList<ModelStraightReinforcementAxis>? ResolvePlaneCutAxes(DbvDocument modelOptions, double actualDiameter) =>
        Internal.GeneratedReinforcementAxesReader.ReadPlaneCutAxes(this, modelOptions, actualDiameter);
}

/// <summary>The first straight axis and its translations along a generated reinforcement group.</summary>
/// <param name="ReferencePath">The two endpoints of the first axis in model millimetres.</param>
/// <param name="Placement">Translations of the axes along the guide, in model millimetres.</param>
public sealed record ModelGeneratedReinforcementAxes(ModelReinforcementPath ReferencePath, ModelReinforcementGroupPlacement Placement);

/// <summary>The endpoints of one straight reinforcing bar axis in model millimetres.</summary>
/// <param name="Start">The lower endpoint along the source frame's Z axis.</param>
/// <param name="End">The upper endpoint along the source frame's Z axis.</param>
public readonly record struct ModelStraightReinforcementAxis(ModelVector3D Start, ModelVector3D End);

/// <summary>Two opposing corners of a saved generated reinforcement extent.</summary>
/// <param name="Min">The smallest coordinate along each stored axis.</param>
/// <param name="Max">The largest coordinate along each stored axis.</param>
public readonly record struct ReinforcementGroupBounds(ModelVector3D Min, ModelVector3D Max);

/// <summary>A member linked to a generated reinforcement group.</summary>
/// <param name="Id">The member identifier in the table 16 relationship.</param>
/// <param name="Guid">The GUID from an active table 131 row, when resolved.</param>
/// <param name="Numbering">The numbering entry referenced from table 105, when resolved.</param>
public readonly record struct ModelGeneratedReinforcementMember(int Id, Guid? Guid, ReinforcementNumberingRow? Numbering);
