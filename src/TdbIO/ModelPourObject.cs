namespace TdbIO;

/// <summary>A stored type-90, subtype-0 concrete pour object.</summary>
public sealed class ModelPourObject : ModelObject
{
    internal const int TypeCode = 90;

    internal ModelPourObject(ObjectRow row, int phase,
        IReadOnlyDictionary<string, string>? stringAttributes, IReadOnlyDictionary<string, double>? numericAttributes)
        : base(row.Id, row.Guid, row.Type, row.Subtype, phase, row.ParentId > 0 ? row.ParentId : null,
            row.AssemblyId > 0 ? row.AssemblyId : null, stringAttributes, numericAttributes)
    {
    }

    /// <summary>The saved class, when a unique table 100 record is present.</summary>
    public int? Class { get; internal set; }

    /// <summary>The saved pour type name, when available.</summary>
    public string? PourType { get; internal set; }

    /// <summary>The saved pour unit identifier from table 100, when present.</summary>
    public int? PourUnitId { get; internal set; }

    /// <summary>The pour unit, when both saved references agree.</summary>
    public ModelPourUnit? PourUnit { get; internal set; }

    /// <summary>The distinct saved object identifiers from relationships of type 99, in file order.</summary>
    /// <remarks>These identifiers can include generated members without an entry in <see cref="TeklaModel.Objects"/>.</remarks>
    public IReadOnlyList<int> RelatedObjectIds { get; internal set; } = [];
}
