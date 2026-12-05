using System.Globalization;

namespace TdbIO;

/// <summary>Represents an in-memory, read-only object model decoded from a Tekla Structures model database (.db1).</summary>
/// <remarks>The IFC output of the model is in <c>Compatibility/Ifc/TeklaModel.Ifc.cs</c>: it is not part of the native engine build
/// (<c>BuildNativeCoreOnly</c>), which the scene adapter is compiled against.</remarks>
public sealed partial class TeklaModel
{
    private readonly Dictionary<int, ModelObject> _objectsById;
    private readonly Dictionary<Guid, ModelObject> _objectsByGuid;
    private readonly Dictionary<int, ModelAssembly> _assembliesById;
    private readonly Dictionary<int, ModelPart> _partsById;
    private readonly Dictionary<int, ModelBolt> _boltsById;
    private readonly Dictionary<int, ModelWeld> _weldsById;
    private readonly Lazy<ILookup<int, Db1AttributeReference>> _attributeReferences;
    private readonly Lazy<ILookup<int, Db1NumberingReference>> _numberingReferences;
    private readonly Lazy<ILookup<int, Db1ModificationEvent>> _modificationEvents;
    private readonly Lazy<ILookup<int, Db1BoltHoleSnapshot>> _boltHoleSnapshots;
    private readonly Lazy<Dictionary<int, ModelGeneratedReinforcementMember>> _generatedMembersById;
    private readonly Lazy<ILookup<Guid, ModelGeneratedReinforcementMember>> _generatedMembersByGuid;
    private readonly Lazy<Db1ProjectInfo?> _projectInfo;
    private readonly Lazy<IReadOnlyList<Db1PhaseDefinition>> _phaseDefinitions;
    private readonly Lazy<IReadOnlyList<Db1BasePoint>> _basePoints;
    private readonly Lazy<IReadOnlyList<Db1ReferenceModel>> _referenceModels;
    private readonly Lazy<IReadOnlyList<Db1ReferenceModelObjectIdentity>> _referenceModelObjectIdentities;
    private readonly Lazy<ILookup<int, Db1ReferenceModelRevision>> _referenceModelRevisions;

    internal TeklaModel(
        Db1Document document,
        Guid modelGuid,
        IReadOnlyList<ModelAssembly> assemblies,
        IReadOnlyList<ModelPart> parts,
        IReadOnlyList<ModelBolt> bolts,
        IReadOnlyList<ModelWeld> welds,
        IReadOnlyList<ModelObject> objects,
        IReadOnlyList<TableSection>? sections = null)
    {
        Document = document ?? throw new ArgumentNullException(nameof(document));
        ModelGuid = modelGuid;
        Assemblies = assemblies ?? Array.Empty<ModelAssembly>();
        Parts = parts ?? Array.Empty<ModelPart>();
        Bolts = bolts ?? Array.Empty<ModelBolt>();
        Welds = welds ?? Array.Empty<ModelWeld>();
        Objects = objects ?? Array.Empty<ModelObject>();
        _attributeReferences = new(() => Document.ReadAttributeReferences().ToLookup(reference => reference.ObjectId));
        _numberingReferences = new(() => Document.ReadNumberingReferences().ToLookup(reference => reference.Association.Id));
        _modificationEvents = new(() => Document.ReadModificationEvents().ToLookup(item => item.Modification.Id));
        _boltHoleSnapshots = new(() => Document.ReadBoltHoleSnapshots().ToLookup(item => item.Snapshot.BoltId));
        var metadataSections = new Lazy<IReadOnlyList<TableSection>>(() => sections ?? Document.ReadTables());
        _projectInfo = new(() => Internal.Db1ProjectInfoReader.Read(Document.Payload.Span, metadataSections.Value));
        _phaseDefinitions = new(() => Internal.Db1PhaseDefinitionReader.Read(Document.Payload, metadataSections.Value,
            activeOnly: true).ToList().AsReadOnly());
        _basePoints = new(() => Internal.Db1BasePointReader.Read(Document.Payload, metadataSections.Value));
        _referenceModels = new(() => Internal.Db1ReferenceModelReader.Read(Document.Payload.Span, metadataSections.Value));
        _referenceModelObjectIdentities = new(() => Internal.Db1ReferenceModelReader.ReadObjectIdentities(metadataSections.Value));
        _referenceModelRevisions = new(() => Internal.Db1ReferenceModelReader.ReadRevisions(Document.Payload, metadataSections.Value)
            .ToLookup(revision => revision.ReferenceModelId));
        _generatedMembersById = new(() => GeneratedReinforcementGroups.SelectMany(group => group.Members)
            .DistinctBy(member => member.Id).ToDictionary(member => member.Id));
        _generatedMembersByGuid = new(() => _generatedMembersById.Value.Values
            .Where(member => member.Guid is Guid guid && guid != Guid.Empty)
            .ToLookup(member => member.Guid.GetValueOrDefault()));

        _objectsById = new(Objects.Count);
        _objectsByGuid = new(Objects.Count);
        foreach (var obj in Objects)
        {
            _objectsById[obj.Id] = obj;
            if (obj.Guid != Guid.Empty)
                _objectsByGuid[obj.Guid] = obj;
        }

        _assembliesById = new(Assemblies.Count);
        foreach (var a in Assemblies) _assembliesById[a.Id] = a;

        _partsById = new(Parts.Count);
        foreach (var p in Parts) _partsById[p.Id] = p;

        _boltsById = new(Bolts.Count);
        foreach (var b in Bolts) _boltsById[b.Id] = b;

        _weldsById = new(Welds.Count);
        foreach (var w in Welds) _weldsById[w.Id] = w;
    }

    /// <summary>The source model database document.</summary>
    public Db1Document Document { get; }

    /// <summary>The unique model identifier (GUID).</summary>
    public Guid ModelGuid { get; }

    /// <summary>The saved project information, when the active record is available and unambiguous.</summary>
    public Db1ProjectInfo? ProjectInfo => _projectInfo.Value;

    /// <summary>The active saved phase definitions in file order.</summary>
    public IReadOnlyList<Db1PhaseDefinition> PhaseDefinitions => _phaseDefinitions.Value;

    /// <summary>The active saved base points in file order.</summary>
    public IReadOnlyList<Db1BasePoint> BasePoints => _basePoints.Value;

    /// <summary>The active saved references to external models in file order.</summary>
    public IReadOnlyList<Db1ReferenceModel> ReferenceModels => _referenceModels.Value;

    /// <summary>The saved reference object identities in table 75 order.</summary>
    public IReadOnlyList<Db1ReferenceModelObjectIdentity> ReferenceModelObjectIdentities => _referenceModelObjectIdentities.Value;

    /// <summary>Gets the revisions of the reference model with the given saved identifier, in stored list order.</summary>
    /// <param name="referenceModelId">The identifier of the saved reference model.</param>
    /// <returns>The revisions, or an empty sequence when the reference model has no saved revision list.</returns>
    /// <exception cref="InvalidDataException">A revision or its list cannot be read or resolved uniquely.</exception>
    public IEnumerable<Db1ReferenceModelRevision> GetReferenceModelRevisions(int referenceModelId) =>
        _referenceModelRevisions.Value[referenceModelId];

    /// <summary>All assemblies in the model.</summary>
    public IReadOnlyList<ModelAssembly> Assemblies { get; }

    /// <summary>All stored part records, including geometry operands.</summary>
    public IReadOnlyList<ModelPart> Parts { get; }

    /// <summary>All bolt groups in the model.</summary>
    public IReadOnlyList<ModelBolt> Bolts { get; }

    /// <summary>All welds in the model.</summary>
    public IReadOnlyList<ModelWeld> Welds { get; }

    /// <summary>All active reinforcement objects in the model.</summary>
    public IReadOnlyList<ModelReinforcement> Reinforcements { get; internal init; } = [];

    /// <summary>All active type-74, subtype-0 reinforcement splices in the model.</summary>
    public IReadOnlyList<ModelReinforcementSplice> ReinforcementSplices { get; internal init; } = [];

    /// <summary>All active type-10247, subtype-0 generated reinforcement groups in the model.</summary>
    public IReadOnlyList<ModelGeneratedReinforcementGroup> GeneratedReinforcementGroups { get; internal init; } = [];

    /// <summary>All active type-97, subtype-1 RebarSet leg surfaces in the model.</summary>
    public IReadOnlyList<ModelRebarLegSurface> RebarLegSurfaces { get; internal init; } = [];

    /// <summary>All active RebarSet end detail modifiers and splitters in the model.</summary>
    public IReadOnlyList<ModelRebarModifier> RebarModifiers { get; internal init; } = [];

    /// <summary>All active type-90, subtype-0 pour objects in the model.</summary>
    public IReadOnlyList<ModelPourObject> PourObjects { get; internal init; } = [];

    /// <summary>All active type-101, subtype-0 pour units in the model.</summary>
    public IReadOnlyList<ModelPourUnit> PourUnits { get; internal init; } = [];

    /// <summary>All model objects, including parts, assemblies, bolts, welds, reinforcement and connections.</summary>
    public IReadOnlyList<ModelObject> Objects { get; }

    /// <summary>Resolved fittings and plane cuts in relationship row order.</summary>
    public IReadOnlyList<ModelPlaneOperation> PlaneOperations { get; internal init; } = [];

    /// <summary>Resolves supported coaxial round extensions, keyed by host part identifier.</summary>
    /// <remarks>Each result requires a single type-38 relationship with an unshared solid operand and verified
    /// end-to-end placement. The host and operand remain in <see cref="Parts"/>.</remarks>
    public IReadOnlyDictionary<int, ModelRoundExtension> ResolveRoundExtensions() =>
        Internal.StraightMemberFrameReader.ReadRoundExtensions(Parts);

    /// <summary>Finds any model object by its integer identifier, or returns <c>null</c> if not found.</summary>
    public ModelObject? FindObject(int id) => _objectsById.GetValueOrDefault(id);

    /// <summary>Finds any model object by its GUID, or returns <c>null</c> if not found.</summary>
    public ModelObject? FindObject(Guid guid) => _objectsByGuid.GetValueOrDefault(guid);

    /// <summary>Finds an assembly by its integer identifier, or returns <c>null</c> if not found.</summary>
    public ModelAssembly? FindAssembly(int id) => _assembliesById.GetValueOrDefault(id);

    /// <summary>Finds a part by its integer identifier, or returns <c>null</c> if not found.</summary>
    public ModelPart? FindPart(int id) => _partsById.GetValueOrDefault(id);

    /// <summary>Finds a bolt group by its integer identifier, or returns <c>null</c> if not found.</summary>
    public ModelBolt? FindBolt(int id) => _boltsById.GetValueOrDefault(id);

    /// <summary>Finds a weld by its integer identifier, or returns <c>null</c> if not found.</summary>
    public ModelWeld? FindWeld(int id) => _weldsById.GetValueOrDefault(id);

    /// <summary>Finds a pour object by its integer identifier, or returns <c>null</c> if not found.</summary>
    public ModelPourObject? FindPourObject(int id) => FindObject(id) as ModelPourObject;

    /// <summary>Finds a pour unit by its integer identifier, or returns <c>null</c> if not found.</summary>
    public ModelPourUnit? FindPourUnit(int id) => FindObject(id) as ModelPourUnit;

    /// <summary>Finds reinforcement by its integer identifier, or returns <c>null</c> if not found.</summary>
    public ModelReinforcement? FindReinforcement(int id) => FindObject(id) as ModelReinforcement;

    /// <summary>Finds a RebarSet leg surface by identifier, or returns null if absent.</summary>
    public ModelRebarLegSurface? FindRebarLegSurface(int id) => FindObject(id) as ModelRebarLegSurface;

    /// <summary>Finds a RebarSet end detail modifier or splitter by identifier.</summary>
    public ModelRebarModifier? FindRebarModifier(int id) => FindObject(id) as ModelRebarModifier;

    /// <summary>Finds a generated reinforcement group by its integer identifier, when present.</summary>
    public ModelGeneratedReinforcementGroup? FindGeneratedReinforcementGroup(int id) =>
        FindObject(id) as ModelGeneratedReinforcementGroup;

    /// <summary>Finds a generated reinforcement member by its stored identifier, when present.</summary>
    public ModelGeneratedReinforcementMember? FindGeneratedReinforcementMember(int id) =>
        _generatedMembersById.Value.TryGetValue(id, out var member) ? member : null;

    /// <summary>Finds a generated reinforcement member by its unique stored GUID, when present.</summary>
    public ModelGeneratedReinforcementMember? FindGeneratedReinforcementMember(Guid guid)
    {
        using var matches = _generatedMembersByGuid.Value[guid].GetEnumerator();
        if (!matches.MoveNext()) return null;
        var member = matches.Current;
        return matches.MoveNext() ? null : member;
    }

    /// <summary>Gets the active attribute references whose stored object identifier matches <paramref name="objectId"/>.</summary>
    /// <param name="objectId">The stored identifier of the object holding the attributes.</param>
    /// <returns>References in file order, including repeated names and references without a value row.
    /// The result is empty when the file has no references for the identifier.</returns>
    /// <remarks>The first call indexes all references in the source document.</remarks>
    /// <exception cref="InvalidDataException">The model tables or an attribute name cannot be read.</exception>
    public IEnumerable<Db1AttributeReference> GetAttributeReferences(int objectId) => _attributeReferences.Value[objectId];

    /// <summary>Gets the saved numbering associations for an object or generated member identifier.</summary>
    /// <returns>The associations in file order, including superseded rows.</returns>
    /// <remarks>The first call indexes the saved table 105 rows of the source document.</remarks>
    /// <exception cref="InvalidDataException">The model tables cannot be read.</exception>
    public IEnumerable<Db1NumberingReference> GetNumberingReferences(int objectId) => _numberingReferences.Value[objectId];

    /// <summary>Gets saved modification events by the object identifier in the event body.</summary>
    /// <returns>The matching events in file order, including superseded rows.</returns>
    /// <remarks>The first call indexes the saved table 132 rows of the source document.</remarks>
    /// <exception cref="InvalidDataException">The model tables cannot be read.</exception>
    public IEnumerable<Db1ModificationEvent> GetModificationEvents(int objectId) => _modificationEvents.Value[objectId];

    /// <summary>Gets the saved hole snapshots with the specified bolt group identifier.</summary>
    /// <returns>The matching snapshots in file order, including superseded rows.</returns>
    /// <remarks>The first call indexes the saved table 10000212 rows of the source document.</remarks>
    /// <exception cref="InvalidDataException">The model tables cannot be read.</exception>
    public IEnumerable<Db1BoltHoleSnapshot> GetBoltHoleSnapshots(int boltId) => _boltHoleSnapshots.Value[boltId];

    /// <summary>Serializes the decoded model to a JSON string.</summary>
    /// <param name="indented">Whether to format the JSON with indentation.</param>
    /// <returns>A JSON string representation of the model.</returns>
    public string ToJson(bool indented = false) => ToJson(indented, includeProjectMetadata: false);

    /// <summary>Serializes the decoded model to a JSON string.</summary>
    /// <param name="indented">Whether to format the JSON with indentation.</param>
    /// <param name="includeProjectMetadata">Whether to include saved project information, phases, base points and reference models.</param>
    /// <returns>A JSON string representation of the model.</returns>
    public string ToJson(bool indented, bool includeProjectMetadata) =>
        Internal.ModelJsonWriter.ToJson(this, indented, includeProjectMetadata);

    /// <summary>Writes the decoded model as JSON to a stream.</summary>
    /// <param name="stream">The output stream.</param>
    /// <param name="indented">Whether to format the JSON with indentation.</param>
    public void WriteJson(Stream stream, bool indented = false) => WriteJson(stream, indented, includeProjectMetadata: false);

    /// <summary>Writes the decoded model as JSON to a stream.</summary>
    /// <param name="stream">The output stream.</param>
    /// <param name="indented">Whether to format the JSON with indentation.</param>
    /// <param name="includeProjectMetadata">Whether to include saved project information, phases, base points and reference models.</param>
    public void WriteJson(Stream stream, bool indented, bool includeProjectMetadata) =>
        Internal.ModelJsonWriter.Write(this, stream, indented, includeProjectMetadata);

    /// <summary>Writes the decoded model as JSON using a <see cref="System.Text.Json.Utf8JsonWriter"/>.</summary>
    /// <param name="writer">The UTF-8 JSON writer.</param>
    public void WriteJson(System.Text.Json.Utf8JsonWriter writer) => WriteJson(writer, includeProjectMetadata: false);

    /// <summary>Writes the decoded model as JSON using a <see cref="System.Text.Json.Utf8JsonWriter"/>.</summary>
    /// <param name="writer">The UTF-8 JSON writer.</param>
    /// <param name="includeProjectMetadata">Whether to include saved project information, phases, base points and reference models.</param>
    public void WriteJson(System.Text.Json.Utf8JsonWriter writer, bool includeProjectMetadata) =>
        Internal.ModelJsonWriter.Write(this, writer, includeProjectMetadata);

    /// <summary>Validates that all geometric coordinates, lengths and numeric attributes are finite floating-point numbers.</summary>
    /// <exception cref="InvalidDataException">Thrown when any coordinate, dimension or numeric attribute is NaN or Infinity.</exception>
    public void ValidateFiniteNumbers()
    {
        static void Check(string propertyName, double value, long offset = 0)
        {
            if (!double.IsFinite(value))
                throw Internal.FormatError.At(string.Create(CultureInfo.InvariantCulture, $"Non-finite number {value} in '{propertyName}'"), offset);
        }

        static void CheckPoint(ModelPoint pt)
        {
            long ptOff = pt.Offset;
            Check("x", pt.X, ptOff > 0 ? ptOff + 8 : 0);
            Check("y", pt.Y, ptOff > 0 ? ptOff + 16 : 0);
            Check("z", pt.Z, ptOff > 0 ? ptOff + 24 : 0);
        }

        static void CheckAttributes(ModelObject obj)
        {
            foreach (var (k, v) in obj.NumericAttributes)
            {
                long off = obj.NumericAttributeOffsets?.GetValueOrDefault(k) ?? 0;
                Check(k, v, off);
            }
        }

        foreach (var p in Parts)
        {
            Check("length", p.Length, p.LengthOffset);
            if (p.StartPoint.HasValue) CheckPoint(p.StartPoint.Value);
            if (p.EndPoint.HasValue) CheckPoint(p.EndPoint.Value);
            if (p.CoordinateSystem.HasValue)
            {
                var cs = p.CoordinateSystem.Value;
                long csOff = cs.Offset;
                Check("x", cs.X, csOff > 0 ? csOff + 8 : 0);
                Check("y", cs.Y, csOff > 0 ? csOff + 16 : 0);
                Check("z", cs.Z, csOff > 0 ? csOff + 24 : 0);
                Check("length", cs.Length, csOff > 0 ? csOff + 32 : 0);
            }
            CheckAttributes(p);
        }

        foreach (var a in Assemblies)
        {
            CheckAttributes(a);
        }

        foreach (var b in Bolts)
        {
            if (b.FirstPoint.HasValue) CheckPoint(b.FirstPoint.Value);
            if (b.SecondPoint.HasValue) CheckPoint(b.SecondPoint.Value);
            foreach (var h in b.Holes)
            {
                long hOff = h.Offset;
                Check("pointZ", h.PointZ, hOff > 0 ? hOff + 16 : 0);
                Check("length", h.Length, hOff > 0 ? hOff + 24 : 0);
                Check("shorteningLength", h.ShorteningLength, hOff > 0 ? hOff + 40 : 0);
            }
            foreach (var pos in b.Positions)
            {
                long posOff = pos.Offset;
                Check("x", pos.X, posOff > 0 ? posOff + 8 : 0);
                Check("y", pos.Y, posOff > 0 ? posOff + 16 : 0);
                Check("z", pos.Z, posOff > 0 ? posOff + 24 : 0);
            }
            CheckAttributes(b);
        }

        foreach (var w in Welds)
        {
            CheckAttributes(w);
        }

        foreach (var reinforcement in Reinforcements)
        {
            CheckAttributes(reinforcement);
        }

        foreach (var pour in PourObjects)
        {
            CheckAttributes(pour);
        }

        foreach (var unit in PourUnits)
        {
            CheckAttributes(unit);
        }

        foreach (var surface in RebarLegSurfaces)
        {
            CheckAttributes(surface);
        }

        foreach (var modifier in RebarModifiers)
        {
            CheckAttributes(modifier);
        }

        foreach (var splice in ReinforcementSplices)
        {
            if (splice.StoredSplice is { } stored)
            {
                Check("lapLength", stored.LapLength, splice.StoredSpliceOffset + 24);
                Check("field32", stored.Field32, splice.StoredSpliceOffset + 32);
                Check("field40", stored.Field40, splice.StoredSpliceOffset + 40);
            }
            CheckAttributes(splice);
        }
    }
}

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
            this is ModelReinforcement or ModelPourObject or ModelPourUnit ? nameof(ModelObject) : GetType().Name);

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

/// <summary>Represents a fabricated assembly or precast unit composed of a main part and optional secondary parts.</summary>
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

/// <summary>Represents an individual structural part (steel beam, column, plate, concrete slab, wall, etc.).</summary>
public sealed class ModelPart : ModelObject
{
    internal ModelPart(
        int id,
        Guid guid,
        int type,
        int subtype,
        int phase,
        int? parentId,
        int? assemblyId,
        string name,
        string profile,
        string material,
        string prefix,
        int startNumber,
        int positionNumber,
        int @class,
        string finish,
        ModelPoint? startPoint,
        ModelPoint? endPoint,
        double length,
        ModelCoordsys? coordinateSystem,
        IReadOnlyDictionary<string, string>? stringAttributes = null,
        IReadOnlyDictionary<string, double>? numericAttributes = null,
        long lengthOffset = 0)
        : base(id, guid, type, subtype, phase, parentId, assemblyId, stringAttributes, numericAttributes)
    {
        Name = name ?? string.Empty;
        Profile = profile ?? string.Empty;
        Material = material ?? string.Empty;
        Prefix = prefix ?? string.Empty;
        StartNumber = startNumber;
        PositionNumber = positionNumber;
        Class = @class;
        Finish = finish ?? string.Empty;
        StartPoint = startPoint;
        EndPoint = endPoint;
        Length = length;
        CoordinateSystem = coordinateSystem;
        LengthOffset = lengthOffset;
        Bolts = Array.Empty<ModelBolt>();
        Welds = Array.Empty<ModelWeld>();
    }

    internal long LengthOffset { get; init; }

    /// <summary>The part name (e.g. "BEAM", "COLUMN", "PLATE").</summary>
    public string Name { get; }

    /// <summary>The resolved profile name (e.g. "HEA300", "IPE200", "PL10*150").</summary>
    public string Profile { get; }

    /// <summary>The material grade name (e.g. "S355J2", "S235JR", "C30/37").</summary>
    public string Material { get; }

    /// <summary>The part numbering prefix (e.g. "b", "p").</summary>
    public string Prefix { get; }

    /// <summary>The start number for part numbering.</summary>
    public int StartNumber { get; }

    /// <summary>The stored one-based position within the numbering series.</summary>
    public int PositionNumber { get; }

    /// <summary>The fabrication position used in the part mark, when the series start and stored position are positive.</summary>
    public long? FabricationPositionNumber => StartNumber > 0 && PositionNumber > 0
        ? (long)StartNumber + PositionNumber - 1
        : null;

    /// <summary>The numbering prefix followed by the fabrication position, or the stored position if it cannot be resolved.</summary>
    public string Mark => Prefix + (FabricationPositionNumber ?? PositionNumber).ToString(CultureInfo.InvariantCulture);

    /// <summary>The part display class / color index.</summary>
    public int Class { get; }

    /// <summary>The surface finish description.</summary>
    public string Finish { get; }

    /// <summary>The parent assembly this part belongs to, or <c>null</c> if standalone.</summary>
    public ModelAssembly? Assembly { get; internal set; }

    /// <summary>Whether this part is the main part of its assembly.</summary>
    public bool IsMainPart => Assembly?.MainPart == this;

    /// <summary>The start point coordinate in model space.</summary>
    public ModelPoint? StartPoint { get; }

    /// <summary>The end point coordinate in model space.</summary>
    public ModelPoint? EndPoint { get; }

    /// <summary>The geometric length of the part.</summary>
    public double Length { get; }

    /// <summary>The legacy table 3 lookup by coordinate system identifier. Use <see cref="LocalFrame"/> for the part's frame.</summary>
    public ModelCoordsys? CoordinateSystem { get; }

    /// <summary>The origin and stored axes of the part, or null when the directions could not be resolved.</summary>
    public ModelPartFrame? LocalFrame { get; internal init; }

    internal long? LocalAxesCreationTimeId { get; init; }

    internal long PartRecordTimeId { get; init; }

    /// <summary>True when one active table 119 positioning record resolves and all fields after its ID are zero.</summary>
    public bool HasDefaultPositioning { get; internal init; }

    /// <summary>The unique active table 119 record referenced by the part, or null when unavailable.</summary>
    public PositioningRow? StoredPositioning { get; internal init; }

    internal long? PositioningCreationTimeId { get; init; }

    /// <summary>The center shift for supported positioning of a straight symmetric I-section, or null if unresolved.</summary>
    public ModelISectionPlacement? ISectionPlacement { get; internal init; }

    /// <summary>Resolves the positioned base geometry of an exact parallel-flange I-section from the supplied catalog.</summary>
    public ModelISectionMemberGeometry? ResolveISectionMemberGeometry(ProfileCatalogDocument? profileCatalog) =>
        Internal.StraightMemberFrameReader.ReadISection(this, profileCatalog);

    /// <summary>The dimensions and lower flange placement of a supported tapered PHI section.</summary>
    public ModelTaperedISection? TaperedISection { get; internal init; }

    /// <summary>Resolves the base end contours of a supported straight tapered I-section in model millimetres.</summary>
    public ModelTaperedSectionGeometry? ResolveTaperedISectionGeometry() => Internal.StraightMemberFrameReader.ReadTaperedI(this);

    /// <summary>Resolves the end contours and outward normals after applying supported fittings to a tapered I-section.</summary>
    public ModelFittedTaperedSectionGeometry? ResolveFittedTaperedISectionGeometry() =>
        Internal.SectionEndFittingReader.ReadTaperedI(this);

    /// <summary>The shape catalog GUID of a supported item, when the model stores one.</summary>
    public Guid? CatalogShapeId { get; internal init; }

    /// <summary>The local frame for an unshifted catalog item, when its saved placement is supported.</summary>
    public ModelPartFrame? CatalogShapeFrame { get; internal init; }

    internal bool HasCatalogShapeDepthTwo { get; init; }

    internal int? CatalogOutlineDepthMode { get; init; }

    /// <summary>Gets the supported fixed profile cross section when the stored placement agrees with the supplied catalogue.</summary>
    /// <remarks>The local frame origin is the placed start of the section axis.</remarks>
    public ProfileCatalogOutline? GetCatalogOutline(ProfileCatalogDocument? catalog) =>
        Internal.ProfileCatalogOutlines.Resolve(this, catalog);

    /// <summary>Resolves the supported fixed catalog outline and its extrusion frame in model millimetres.</summary>
    public ModelCatalogOutlineMemberGeometry? ResolveCatalogOutlineMemberGeometry(ProfileCatalogDocument? catalog) =>
        Internal.ProfileCatalogOutlines.ResolveMember(this, catalog);

    /// <summary>The circular dimensions of a supported straight section or centered round polybeam.</summary>
    public ModelRoundSection? RoundSection { get; internal init; }

    /// <summary>The verified signed center offset along local Z in millimetres for a depth-shifted solid round part.</summary>
    public double? RoundSectionDepthOffset { get; internal init; }

    /// <summary>Resolves the base geometry of a supported straight round member in model millimetres.</summary>
    /// <param name="profileCatalog">An optional catalog for exact circular hollow sections when the part has no saved section.</param>
    /// <returns>The positioned circular section and centers, or null when the section or its placement is unsupported.</returns>
    public ModelRoundMemberGeometry? ResolveRoundMemberGeometry(ProfileCatalogDocument? profileCatalog = null) =>
        Internal.StraightMemberFrameReader.ReadRound(this, profileCatalog);

    /// <summary>Resolves both end faces of a straight circular member with effective fittings.</summary>
    public ModelFittedRoundMemberGeometry? ResolveFittedRoundMemberGeometry(ProfileCatalogDocument? profileCatalog = null) =>
        Internal.SectionEndFittingReader.ReadRound(this, profileCatalog);

    /// <summary>Assigns unambiguous fitting planes to the ends of the saved straight reference axis.</summary>
    /// <remarks>The newest saved fitting relationship takes precedence at each end.
    /// Fittings with indistinguishable creation times must describe the same plane.
    /// The assignment precedes the section geometry checks needed to apply the fittings.</remarks>
    /// <returns>The start and end operations, or null when the reference axis or assignment is unresolved.</returns>
    public ModelEndFittings? ResolveEndFittings() => Internal.SectionEndFittingReader.Read(this);

    /// <summary>Resolves displacements for both ends of a placed straight polygonal extrusion.</summary>
    /// <param name="endVertices">All boundary vertices of both base end faces in model millimetres, including inner
    /// contours if present. Vertices may repeat or be supplied in any order.</param>
    /// <returns>The fit if the vertices lie on two end faces and the assigned planes move them without crossing;
    /// otherwise null.</returns>
    public ModelStraightSectionFit? ResolveStraightSectionFit(IReadOnlyList<ModelVector3D> endVertices) =>
        Internal.SectionEndFittingReader.ReadStraightSection(this, endVertices);

    /// <summary>The nominal dimensions of a supported parametric L section on a straight part.</summary>
    public ModelAngleSection? AngleSection { get; internal init; }

    /// <summary>Offsets of the outside corner and end faces for a supported angle section placement.</summary>
    public ModelAngleSectionPlacement? AngleSectionPlacement { get; internal init; }

    /// <summary>Resolves the nominal positioned section of a supported straight angle member before cuts and fittings.</summary>
    public ModelAngleMemberGeometry? ResolveAngleMemberGeometry() => Internal.StraightMemberFrameReader.ReadAngle(this);

    /// <summary>Resolves the positioned angle and its root and toe arcs before cuts and fittings.</summary>
    /// <param name="profileCatalog">An optional catalog whose exact name and section dimensions must agree with the part.</param>
    /// <returns>The geometry from the matching catalog or a confirmed parametric profile,
    /// or null when placement or corner geometry is unresolved.</returns>
    public ModelAngleProfileGeometry? ResolveAngleProfileGeometry(ProfileCatalogDocument? profileCatalog = null) =>
        Internal.StraightMemberFrameReader.ReadAngleProfile(this, profileCatalog);

    /// <summary>The dimensions of a supported straight or swept solid rectangular section.</summary>
    public ModelRectangularSection? RectangularSection { get; internal init; }

    /// <summary>The two rectangular end sections of a supported PRMD cutting operand.</summary>
    public ModelTaperedRectangularSection? TaperedRectangularSection { get; internal init; }

    /// <summary>Resolves the placed end contours of a supported tapered rectangular cutting operand in model millimetres.</summary>
    public ModelTaperedSectionGeometry? ResolveTaperedRectangularCutGeometry() =>
        Internal.StraightMemberFrameReader.ReadTaperedRectangularCut(this);

    /// <summary>Offsets of the center and end faces for a supported rectangular section placement.</summary>
    public ModelRectangularSectionPlacement? RectangularSectionPlacement { get; internal init; }

    /// <summary>Resolves the base geometry of a supported straight rectangular member before cuts and fittings.</summary>
    public ModelRectangularMemberGeometry? ResolveRectangularMemberGeometry() => Internal.StraightMemberFrameReader.ReadRectangle(this);

    /// <summary>Resolves the end contours and outward normals of a straight rectangular section with effective fittings.</summary>
    public ModelFittedRectangularMemberGeometry? ResolveFittedRectangularMemberGeometry() =>
        Internal.SectionEndFittingReader.ReadRectangle(this);

    /// <summary>Resolves the finite prism of a supported straight rectangular cutting operand in model millimetres.</summary>
    /// <returns>The placed prism, or null when the stored section and reference geometry do not agree.</returns>
    public ModelRectangularMemberGeometry? ResolveRectangularCutGeometry() => Internal.StraightMemberFrameReader.ReadRectangularCut(this);

    /// <summary>Resolves a centered straight rectangular tube using an exact section from the supplied catalog.</summary>
    /// <returns>The base geometry in model millimetres, or null when the section or placement is unresolved.</returns>
    public ModelRectangularHollowMemberGeometry? ResolveRectangularHollowMemberGeometry(ProfileCatalogDocument? profileCatalog) =>
        Internal.StraightMemberFrameReader.ReadRectangularHollow(this, profileCatalog);

    /// <summary>The center offsets for a supported rectangular section on a horizontal polybeam arc.</summary>
    public ModelPolybeamRectangularPlacement? PolybeamRectangularPlacement { get; internal init; }

    /// <summary>Resolves the two circular boundaries of a supported horizontal rectangular polybeam.</summary>
    /// <param name="applyFittings">Whether to resolve the stored vertical fittings at the reference endpoints.</param>
    /// <returns>The geometry in model millimetres, or null when the path or placement is unsupported.
    /// An unresolved fit leaves the boundaries at their reference angles.</returns>
    public ModelRectangularPolybeamGeometry? ResolveRectangularPolybeamGeometry(bool applyFittings = true) =>
        Internal.RectangularPolybeamGeometryReader.Read(this, applyFittings);

    /// <summary>The supported placement of a straight UPE channel, or null when unresolved.</summary>
    public ModelChannelSectionPlacement? ChannelSectionPlacement { get; internal init; }

    /// <summary>Resolves a straight channel using an exact parallel-flange section from the supplied catalog.</summary>
    /// <returns>The base geometry in model millimetres, or null when the section or placement is unresolved.</returns>
    public ModelChannelMemberGeometry? ResolveChannelMemberGeometry(ProfileCatalogDocument? profileCatalog) =>
        Internal.StraightMemberFrameReader.ReadChannel(this, profileCatalog);

    /// <summary>The resolved geometry root and its stored point list, when available.</summary>
    public ModelPartGeometry? StoredGeometry { get; internal init; }

    /// <summary>The open reference path of a supported polybeam or cut operand, when resolved.</summary>
    public ModelPolybeamPath? PolybeamPath { get; internal init; }

    /// <summary>Resolves the circular sweep and any tangent legs of a supported hollow round polybeam.</summary>
    /// <returns>The stock geometry in model millimetres, or null when the path and section do not define a supported sweep.</returns>
    public ModelRoundPolybeamGeometry? ResolveRoundPolybeamGeometry()
    {
        if (PolybeamPath is not { } path || RoundSection is not { InnerDiameter: > 0 } section ||
            !(path.Arc.Radius > section.OuterDiameter / 2 && section.OuterDiameter > section.InnerDiameter) ||
            !double.IsFinite(path.Arc.Radius) || path.Arc.SweepRadians is not (> 0 and <= Math.Tau))
            return null;

        int first = path.Arc.StartVertexIndex;
        if (first < 0 || first >= path.Vertices.Count - 1)
            return null;

        return new ModelRoundPolybeamGeometry(section, path.Arc, path.Vertices[first], path.Vertices[first + 1],
            first > 0 ? path.Vertices[0] : null, path.Vertices.Count > first + 2 ? path.Vertices[^1] : null);
    }

    /// <summary>The resolved solid operations that target this part in relation row order.</summary>
    public IReadOnlyList<ModelPartGeometryOperation> GeometryOperations { get; internal set; } = [];

    /// <summary>Whether this part record is the operand of a resolved part cut.</summary>
    public bool IsCuttingOperand { get; internal set; }

    /// <summary>The face contours of a supported base plate or plate-shaped cut operand.</summary>
    public ModelPlateGeometry? CenteredPlateGeometry { get; internal init; }

    internal ModelPlateGeometry? NumericPlateGeometry { get; init; }

    /// <summary>
    /// Returns the reconstructed base plate or plate-shaped cut operand. For supported plates with an exact numeric profile,
    /// the number is treated as thickness when it is absent from the supplied model catalog.
    /// </summary>
    public ModelPlateGeometry? GetCenteredPlateGeometry(ProfileCatalogDocument? profileCatalog) =>
        CenteredPlateGeometry ??
        (NumericPlateGeometry is { } slab && profileCatalog?.ContainsExactName(Profile) == false ? slab : null);

    /// <summary>All bolts connected to this part.</summary>
    public IReadOnlyList<ModelBolt> Bolts { get; internal set; }

    /// <summary>All welds connected to this part.</summary>
    public IReadOnlyList<ModelWeld> Welds { get; internal set; }

    /// <inheritdoc/>
    public override string ToString() => $"Part #{Id} '{Name}' {Profile} ({Material}) Mark={Mark}";
}

/// <summary>Represents a bolt group connecting two or more parts.</summary>
public sealed class ModelBolt : ModelObject
{
    internal ModelBolt(
        int id,
        Guid guid,
        int type,
        int subtype,
        int phase,
        int? parentId,
        int? assemblyId,
        ModelPoint? firstPoint,
        ModelPoint? secondPoint,
        IReadOnlyList<ModelBoltHole> holes,
        IReadOnlyList<ModelPoint> positions,
        IReadOnlyDictionary<string, string>? stringAttributes = null,
        IReadOnlyDictionary<string, double>? numericAttributes = null)
        : base(id, guid, type, subtype, phase, parentId, assemblyId, stringAttributes, numericAttributes)
    {
        FirstPoint = firstPoint;
        SecondPoint = secondPoint;
        Holes = holes ?? Array.Empty<ModelBoltHole>();
        Positions = positions ?? Array.Empty<ModelPoint>();
        ConnectedParts = Array.Empty<ModelPart>();
    }

    /// <summary>The first reference point / origin of the bolt group.</summary>
    public ModelPoint? FirstPoint { get; }

    /// <summary>The second reference point / direction of the bolt group.</summary>
    public ModelPoint? SecondPoint { get; }

    /// <summary>The parts connected through the bolt holes.</summary>
    public IReadOnlyList<ModelPart> ConnectedParts { get; internal set; }

    /// <summary>The individual holes penetrating the connected parts.</summary>
    public IReadOnlyList<ModelBoltHole> Holes { get; }

    /// <summary>The intermediate coordinates from table 142, in row and endpoint order.</summary>
    public IReadOnlyList<ModelPoint> Positions { get; }

    /// <summary>The stored intermediate point pairs and row counts, in table 142 order.</summary>
    public IReadOnlyList<ModelBoltHoleSpan> HoleSpans { get; internal init; } = [];

    /// <summary>The paired boundaries of part penetrations in hole-number order, when the stored rows agree.</summary>
    public IReadOnlyList<ModelBoltPenetration> Penetrations { get; internal init; } = [];

    internal (long Earliest, long Latest) HoleCreationTimeIds { get; init; }

    /// <summary>The saved table 36 point list reference, or null when the bolt row has no positive list identifier.</summary>
    public ModelBoltPointList? StoredPointList { get; internal init; }

    /// <summary>The unique active table 119 record referenced by the bolt group, or null when unavailable.</summary>
    public PositioningRow? StoredPositioning { get; internal init; }

    /// <summary>The unique active table 108 attribute record referenced by the bolt group, or null when unavailable.</summary>
    public BoltAttrRow? StoredAttributes { get; internal init; }

    /// <summary>Resolves the stored local frame when reference passages through supported part sections select one orientation.</summary>
    /// <returns>A model-space transform including the saved shifts, or null when the frame is unresolved.</returns>
    public ModelBoltFrame? ResolveLocalFrame() => Internal.BoltReferenceFrameReader.Resolve(this);

    /// <summary>Resolves the bolt frame, also checking linked I-sections and angles from the supplied profile catalog.</summary>
    public ModelBoltFrame? ResolveLocalFrame(ProfileCatalogDocument? profileCatalog) =>
        Internal.BoltReferenceFrameReader.Resolve(this, profileCatalog);

    /// <summary>Intersects the individual stored bolt axes with the linked, straight-edged base plates
    /// whose faces match the stored reference penetration.</summary>
    /// <remarks>The intersections describe the base plate contours before cuts and do not include hole diameters.
    /// Unresolved axes, unsupported points and contacts at the contour boundary are omitted.</remarks>
    /// <returns>The intersections in stored point order, then in first reference order within each point.</returns>
    public IReadOnlyList<ModelBoltPlatePassage> ResolvePlatePassages() =>
        Internal.BoltReferenceFrameReader.ResolvePlatePassages(this);

    /// <summary>Intersects individual stored bolt axes with the uncut geometry of supported linked parts.</summary>
    /// <remarks>Includes straight-edged plates, straight rectangular members and confirmed parametric angle members.
    /// Omits unsupported points, unresolved geometry and boundary-only contacts.</remarks>
    /// <returns>The intersections in stored point order, then in first confirmed reference order within each point.
    /// Separate segments through one part follow descending local Z.</returns>
    public IReadOnlyList<ModelBoltBasePassage> ResolveBasePassages() =>
        Internal.BoltReferenceFrameReader.ResolveBasePassages(this);

    /// <summary>Intersects individual bolt axes with supported base geometry, including exact catalog I-sections and angles.</summary>
    public IReadOnlyList<ModelBoltBasePassage> ResolveBasePassages(ProfileCatalogDocument? profileCatalog) =>
        Internal.BoltReferenceFrameReader.ResolveBasePassages(this, profileCatalog);

    /// <summary>Resolves material intervals through a split plate and its linked neighbour when the stored references
    /// confirm the axis and both mirrored frames produce the same world-space intervals.</summary>
    public IReadOnlyList<ModelBoltSplitPlatePassage> ResolveSplitPlatePassages() =>
        Internal.BoltReferenceFrameReader.ResolveSplitPlatePassages(this);

    /// <summary>Resolves the confirmed bolt passages using the supported base geometry or a split-plate layout.</summary>
    /// <param name="profileCatalog">An optional catalog for exact section geometry.</param>
    /// <returns>The base passages when available, otherwise the split-plate passages. Each set retains its native order.</returns>
    public IReadOnlyList<ModelBoltPassage> ResolvePassages(ProfileCatalogDocument? profileCatalog = null) =>
        Internal.BoltReferenceFrameReader.ResolveHoleGeometry(this, profileCatalog, includeRims: false).Passages;

    /// <summary>Resolves the bolt passages and the analytic opening rims on supported planar base faces.</summary>
    /// <remarks>Rims use the saved diameter and tolerance for round holes. The rim centre is the first endpoint
    /// of the confirmed passage. The opening is defined on the base face, before clipping by the part boundary or cuts.</remarks>
    /// <param name="profileCatalog">An optional catalog for exact section geometry.</param>
    public ModelBoltHoleGeometry ResolveHoleGeometry(ProfileCatalogDocument? profileCatalog = null) =>
        Internal.BoltReferenceFrameReader.ResolveHoleGeometry(this, profileCatalog, includeRims: true);

    /// <summary>The assembly this bolt belongs to, or <c>null</c> if not set.</summary>
    public ModelAssembly? Assembly { get; internal set; }

    /// <inheritdoc/>
    public override string ToString() => $"Bolt #{Id} ({Guid}) Holes={Holes.Count} ConnectedParts={ConnectedParts.Count}";
}

/// <summary>A saved point list referenced by a bolt group.</summary>
/// <param name="Id">The list identifier stored in the bolt row.</param>
/// <param name="Points">The ordered points in their stored coordinate frame, or null when the list is unavailable.</param>
public readonly record struct ModelBoltPointList(int Id, IReadOnlyList<GeometryListPoint>? Points);

/// <summary>Represents a structural weld connecting two or more parts.</summary>
public sealed class ModelWeld : ModelObject
{
    internal ModelWeld(
        int id,
        Guid guid,
        int type,
        int subtype,
        int phase,
        int? parentId,
        int? assemblyId,
        int commonAttrId,
        IReadOnlyDictionary<string, string>? stringAttributes = null,
        IReadOnlyDictionary<string, double>? numericAttributes = null)
        : base(id, guid, type, subtype, phase, parentId, assemblyId, stringAttributes, numericAttributes)
    {
        CommonAttrId = commonAttrId;
        ConnectedParts = Array.Empty<ModelPart>();
    }

    /// <summary>The identifier of the common weld attributes row.</summary>
    public int CommonAttrId { get; }

    /// <summary>The saved weld record and all of its attribute references.</summary>
    public WeldingRow? StoredWelding { get; internal init; }

    /// <summary>The unique active row for the first saved seam, when available.</summary>
    public WeldSeamAttrRow? StoredSeam1Attributes { get; internal init; }

    /// <summary>The unique active row for the second saved seam, when available.</summary>
    public WeldSeamAttrRow? StoredSeam2Attributes { get; internal init; }

    /// <summary>The unique active common weld attribute row, when available.</summary>
    public WeldCommonAttrRow? StoredCommonAttributes { get; internal init; }

    /// <summary>The resolved weld reference text, or null if its string reference is unavailable.</summary>
    public string? ReferenceText { get; internal init; }

    /// <summary>The parent connection or component creating this weld, or <c>null</c> if none.</summary>
    public ModelObject? Parent { get; internal set; }

    /// <summary>The assembly this weld belongs to, or <c>null</c> if not set.</summary>
    public ModelAssembly? Assembly { get; internal set; }

    /// <summary>The parts joined by this weld.</summary>
    public IReadOnlyList<ModelPart> ConnectedParts { get; internal set; }

    /// <summary>The saved straight reference segment in model millimetres, when resolved.</summary>
    public ModelWeldSegment? ReferenceSegment { get; internal set; }

    /// <summary>The stored straight seam spans in relationship order.</summary>
    public IReadOnlyList<ModelWeldSeamSegment> SeamSegments { get; internal set; } = [];

    /// <inheritdoc/>
    public override string ToString() => $"Weld #{Id} ({Guid}) AttrId={CommonAttrId}";
}

/// <summary>The endpoints of a stored straight weld reference.</summary>
/// <param name="Start">The first point in model millimetres.</param>
/// <param name="End">The second point in model millimetres.</param>
public readonly record struct ModelWeldSegment(ModelVector3D Start, ModelVector3D End);

/// <summary>A straight span saved by the weld polygon records.</summary>
/// <param name="RecordId">The referenced table 43 identifier.</param>
/// <param name="SeamCode">The saved seam selector code.</param>
/// <param name="Segment">The endpoints in model millimetres.</param>
public readonly record struct ModelWeldSeamSegment(int RecordId, int SeamCode, ModelWeldSegment Segment);

/// <summary>A 3D coordinate point in model space.</summary>
/// <param name="Id">The point identifier.</param>
/// <param name="X">The X coordinate in millimeters.</param>
/// <param name="Y">The Y coordinate in millimeters.</param>
/// <param name="Z">The Z coordinate in millimeters.</param>
public readonly record struct ModelPoint(int Id, double X, double Y, double Z)
{
    internal long Offset { get; init; }

    /// <inheritdoc/>
    public override string ToString() => $"({X:F2}, {Y:F2}, {Z:F2})";
}

/// <summary>A coordinate system origin and scale.</summary>
/// <param name="Id">The coordinate system identifier.</param>
/// <param name="X">Origin X coordinate.</param>
/// <param name="Y">Origin Y coordinate.</param>
/// <param name="Z">Origin Z coordinate.</param>
/// <param name="Length">Length or scale factor.</param>
public readonly record struct ModelCoordsys(int Id, double X, double Y, double Z, double Length)
{
    internal long Offset { get; init; }

    /// <inheritdoc/>
    public override string ToString() => $"Origin=({X:F2}, {Y:F2}, {Z:F2}), Length={Length:F2}";
}

/// <summary>The coordinate frame stored for a model part.</summary>
/// <param name="Origin">The position of the local origin in model millimetres.</param>
/// <param name="Axes">The two stored axis vectors and their attribute identifier.</param>
public readonly record struct ModelPartFrame(ModelVector3D Origin, CoordsysAxesRow Axes);

/// <summary>A single hole in a connected part penetrated by a bolt group.</summary>
/// <param name="No">The hole index in the group.</param>
/// <param name="PartId">The identifier of the penetrated part.</param>
/// <param name="Part">The resolved penetrated part, or <c>null</c> if not found.</param>
/// <param name="PointZ">The Z offset along the bolt axis.</param>
/// <param name="Length">The grip length in this part.</param>
/// <param name="LongHoleDir">Slotted hole direction.</param>
/// <param name="LongHoleType">Slotted hole type.</param>
/// <param name="ShorteningLength">Hole shortening length.</param>
public readonly record struct ModelBoltHole(
    int No,
    int PartId,
    ModelPart? Part,
    double PointZ,
    double Length,
    int LongHoleDir,
    int LongHoleType,
    double ShorteningLength)
{
    internal long Offset { get; init; }

    /// <inheritdoc/>
    public override string ToString() => $"Hole #{No} in Part #{PartId} Grip={Length:F1}";
}

/// <summary>Utilities for buildingSMART IFC GlobalId generation and conversion.</summary>
public static class TeklaIfcGuid
{
    /// <summary>Converts a .NET Guid to a 22-character buildingSMART IFC GlobalId.</summary>
    public static string ToIfcGuid(Guid guid) => Internal.IfcGuid.ToIfcGuid(guid);

    /// <summary>Generates a deterministic 22-character buildingSMART IFC GlobalId from an element identifier.</summary>
    public static string FromElementId(int elemId, string ns = "Tekla") => Internal.IfcGuid.FromElementId(elemId, ns);
}
