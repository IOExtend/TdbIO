namespace TdbIO;

/// <summary>Base class for all entities in a Tekla Structures model.</summary>
public class ModelObject
{
    /// <summary>Initializes a new instance of <see cref="ModelObject"/>.</summary>
    public ModelObject(
        int id,
        Guid guid,
        int type,
        int subtype,
        int phase,
        int? parentId,
        int? assemblyId,
        IReadOnlyDictionary<string, string>? stringAttributes = null,
        IReadOnlyDictionary<string, double>? numericAttributes = null)
    {
        Id = id;
        Guid = guid;
        Type = type;
        Subtype = subtype;
        Phase = phase;
        ParentId = parentId;
        AssemblyId = assemblyId;
        StringAttributes = stringAttributes ?? new Dictionary<string, string>();
        NumericAttributes = numericAttributes ?? new Dictionary<string, double>();
    }

    internal IReadOnlyDictionary<string, long>? NumericAttributeOffsets { get; init; }

    /// <summary>The unique integer identifier of the object (primary key in the database).</summary>
    public int Id { get; }

    /// <summary>The unique RFC 4122 GUID of the object.</summary>
    public Guid Guid { get; }

    /// <summary>The 22-character buildingSMART IFC GlobalId corresponding to <see cref="Guid"/>, or derived from <see cref="Id"/>.</summary>
    public string IfcGuid => Guid != Guid.Empty
        ? Internal.IfcGuid.ToIfcGuid(Guid)
        // Keep derived IDs stable for types previously represented by ModelObject.
        : Internal.IfcGuid.FromElementId(Id,
            this is ModelConnection or ModelMacroComponent or ModelReinforcement or ModelPourObject or ModelPourUnit
                ? nameof(ModelObject) : GetType().Name);

    /// <summary>The stored database object type code (e.g. 2 for part, 9 for fitting or 12 for plane cut).</summary>
    public int Type { get; }

    /// <summary>The object subtype code.</summary>
    public int Subtype { get; }

    /// <summary>The project phase number this object belongs to.</summary>
    public int Phase { get; }

    /// <summary>The parent object identifier, or <c>null</c> if none.</summary>
    public int? ParentId { get; }

    /// <summary>The identifier of the assembly this object belongs to, or <c>null</c> if none.</summary>
    public int? AssemblyId { get; }

    /// <summary>User-defined and system string attributes associated with this object.</summary>
    public IReadOnlyDictionary<string, string> StringAttributes { get; }

    /// <summary>User-defined and system numeric attributes associated with this object.</summary>
    public IReadOnlyDictionary<string, double> NumericAttributes { get; }

    /// <summary>The resolved fittings and plane cuts that target this object in relationship row order.</summary>
    public IReadOnlyList<ModelPlaneOperation> PlaneOperations { get; internal set; } = [];

    internal int StoredPlaneOperationCount { get; set; }

    /// <summary>Gets a string attribute value by name, or <c>null</c> if not set.</summary>
    public string? GetStringAttribute(string name) =>
        StringAttributes.TryGetValue(name, out var value) ? value : null;

    /// <summary>Gets a numeric attribute value by name, or <c>null</c> if not set.</summary>
    public double? GetNumericAttribute(string name) =>
        NumericAttributes.TryGetValue(name, out var value) ? value : null;

    /// <inheritdoc/>
    public override string ToString() => $"{GetType().Name} #{Id} ({Guid})";
}
