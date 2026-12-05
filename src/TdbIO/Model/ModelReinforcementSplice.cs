namespace TdbIO;

/// <summary>A stored type-74, subtype-0 reinforcement splice.</summary>
public sealed class ModelReinforcementSplice : ModelObject
{
    internal const int TypeCode = 74;

    internal ModelReinforcementSplice(ObjectRow row, int phase,
        IReadOnlyDictionary<string, string>? stringAttributes, IReadOnlyDictionary<string, double>? numericAttributes)
        : base(row.Id, row.Guid, row.Type, row.Subtype, phase, row.ParentId > 0 ? row.ParentId : null,
            row.AssemblyId > 0 ? row.AssemblyId : null, stringAttributes, numericAttributes)
    {
    }

    /// <summary>The unique active table 78 row, when present.</summary>
    public ReinforcementSpliceRow? StoredSplice { get; internal set; }

    internal long StoredSpliceOffset { get; set; }

    /// <summary>The first reinforcement operand, when present in the model.</summary>
    public ModelReinforcement? FirstReinforcement { get; internal set; }

    /// <summary>The second reinforcement operand, when present in the model.</summary>
    public ModelReinforcement? SecondReinforcement { get; internal set; }
}
