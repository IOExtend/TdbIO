namespace TdbIO;

/// <summary>Represents a fabricated assembly, precast unit or reinforcement assembly.</summary>
public sealed class ModelAssembly : ModelObject
{
    internal ModelAssembly(
        int id,
        Guid guid,
        int type,
        int subtype,
        int phase,
        int? parentId,
        string name,
        string prefix,
        int startNumber,
        int positionNumber,
        int assemblyType,
        int @class,
        IReadOnlyDictionary<string, string>? stringAttributes = null,
        IReadOnlyDictionary<string, double>? numericAttributes = null)
        : base(id, guid, type, subtype, phase, parentId, id, stringAttributes, numericAttributes)
    {
        Name = name ?? string.Empty;
        Prefix = prefix ?? string.Empty;
        StartNumber = startNumber;
        PositionNumber = positionNumber;
        AssemblyType = assemblyType;
        Class = @class;
        Secondaries = Array.Empty<ModelPart>();
        Parts = Array.Empty<ModelPart>();
        Bolts = Array.Empty<ModelBolt>();
        Welds = Array.Empty<ModelWeld>();
    }

    /// <summary>The assembly name (e.g. "BEAM", "COLUMN", "TRUSS").</summary>
    public string Name { get; }

    /// <summary>The assembly numbering prefix (e.g. "B", "C", "A").</summary>
    public string Prefix { get; }

    /// <summary>The start number for assembly numbering.</summary>
    public int StartNumber { get; }

    /// <summary>The assembly mark position number.</summary>
    public int PositionNumber { get; }

    /// <summary>The assembly type code.</summary>
    public int AssemblyType { get; }

    /// <summary>The assembly class code.</summary>
    public int Class { get; }

    /// <summary>The saved enclosing assembly identifier, or null for a top-level assembly.</summary>
    public int? ParentAssemblyId { get; internal init; }

    /// <summary>The enclosing assembly, when its saved link resolves without a cycle.</summary>
    public ModelAssembly? ParentAssembly { get; internal set; }

    /// <summary>The resolved direct subassemblies in file order.</summary>
    public IReadOnlyList<ModelAssembly> Subassemblies { get; internal set; } = [];

    /// <summary>The main part of the assembly, or <c>null</c> if not yet resolved.</summary>
    public ModelPart? MainPart { get; internal set; }

    /// <summary>The saved identifier of the assembly's main object, when present.</summary>
    public int? MainObjectId { get; internal init; }

    /// <summary>The resolved main part or main reinforcement object of the assembly.</summary>
    public ModelObject? MainObject => (ModelObject?)MainPart ?? MainReinforcement;

    internal ModelReinforcement? MainReinforcement { get; set; }

    /// <summary>The reinforcement objects with a saved membership in this assembly, in file order.</summary>
    public IReadOnlyList<ModelReinforcement> Reinforcements { get; internal set; } = [];

    /// <summary>The secondary parts attached to the assembly.</summary>
    public IReadOnlyList<ModelPart> Secondaries { get; internal set; }

    /// <summary>All parts belonging to the assembly (main part and secondaries).</summary>
    public IReadOnlyList<ModelPart> Parts { get; internal set; }

    /// <summary>All bolts belonging to or connecting parts of this assembly.</summary>
    public IReadOnlyList<ModelBolt> Bolts { get; internal set; }

    /// <summary>All welds assigned to this assembly directly or through a saved parent.</summary>
    public IReadOnlyList<ModelWeld> Welds { get; internal set; }

    /// <inheritdoc/>
    public override string ToString() => $"Assembly #{Id} '{Name}' Mark={Prefix}{PositionNumber} Parts={Parts.Count}";
}
