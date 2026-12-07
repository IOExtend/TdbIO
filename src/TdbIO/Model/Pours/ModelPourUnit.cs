namespace TdbIO;

/// <summary>A stored type-101, subtype-0 concrete pour unit.</summary>
public sealed class ModelPourUnit : ModelObject
{
    internal const int TypeCode = 101;

    internal ModelPourUnit(ObjectRow row, int phase,
        IReadOnlyDictionary<string, string>? stringAttributes, IReadOnlyDictionary<string, double>? numericAttributes)
        : base(row.Id, row.Guid, row.Type, row.Subtype, phase, row.ParentId > 0 ? row.ParentId : null,
            row.AssemblyId > 0 ? row.AssemblyId : null, stringAttributes, numericAttributes)
    {
    }

    /// <summary>The saved pour object identifier from table 135, when present.</summary>
    public int? PourObjectId { get; internal set; }

    /// <summary>The pour object, when both saved references agree.</summary>
    public ModelPourObject? PourObject { get; internal set; }

    /// <summary>The distinct saved member identifiers of the resolved pour object, in relationship row order.</summary>
    /// <remarks>These identifiers can include generated members without an entry in <see cref="TeklaModel.Objects"/>.</remarks>
    public IReadOnlyList<int> RelatedObjectIds => PourObject?.RelatedObjectIds ?? [];
}
