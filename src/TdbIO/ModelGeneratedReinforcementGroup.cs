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
}

/// <summary>Two opposing corners of a saved generated reinforcement extent.</summary>
/// <param name="Min">The smallest coordinate along each stored axis.</param>
/// <param name="Max">The largest coordinate along each stored axis.</param>
public readonly record struct ReinforcementGroupBounds(ModelVector3D Min, ModelVector3D Max);

/// <summary>A member linked to a generated reinforcement group.</summary>
/// <param name="Id">The member identifier in the table 16 relationship.</param>
/// <param name="Guid">The GUID from an active table 131 row, when resolved.</param>
/// <param name="Numbering">The numbering entry referenced from table 105, when resolved.</param>
public readonly record struct ModelGeneratedReinforcementMember(int Id, Guid? Guid, ReinforcementNumberingRow? Numbering);
