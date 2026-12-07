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
    private readonly Lazy<IReadOnlyDictionary<int, ModelObject?>> _componentOwners;
    private readonly Lazy<ILookup<int, Db1AttributeReference>> _attributeReferences;
    private readonly Lazy<ILookup<int, Db1NumberingReference>> _numberingReferences;
    private readonly Lazy<ILookup<int, Db1ModificationEvent>> _modificationEvents;
    private readonly Lazy<ILookup<int, Db1BoltHoleSnapshot>> _boltHoleSnapshots;
    private readonly Lazy<Dictionary<int, ModelGeneratedReinforcementMember>> _generatedMembersById;
    private readonly Lazy<ILookup<Guid, ModelGeneratedReinforcementMember>> _generatedMembersByGuid;
    private readonly Lazy<Db1ProjectInfo?> _projectInfo;
    private readonly Lazy<IReadOnlyList<Db1PhaseDefinition>> _phaseDefinitions;
    private readonly Lazy<IReadOnlyList<Db1BasePoint>> _basePoints;
    private readonly Lazy<IReadOnlyList<Db1Task>> _tasks;
    private readonly Lazy<Dictionary<int, Db1Task>> _tasksById;
    private readonly Lazy<IReadOnlyList<Db1TaskDependency>> _taskDependencies;
    private readonly Lazy<IReadOnlyList<Db1TaskWorkType>> _taskWorkTypes;
    private readonly Lazy<IReadOnlyList<Db1TaskScenario>> _taskScenarios;
    private readonly Lazy<IReadOnlyList<Db1ReferenceModel>> _referenceModels;
    private readonly Lazy<IReadOnlyList<Db1ReferenceModelObjectIdentity>> _referenceModelObjectIdentities;
    private readonly Lazy<ILookup<int, Db1ReferenceModelObjectIdentity>> _referenceModelObjectsByOwner;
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
        _tasks = new(() => Internal.Db1TaskReader.Read(Document.Payload.Span, metadataSections.Value));
        _tasksById = new(() => Tasks.ToDictionary(task => task.Id));
        _taskDependencies = new(() => Internal.Db1TaskDependencyReader.Read(metadataSections.Value));
        _taskWorkTypes = new(() => Internal.Db1TaskWorkTypeReader.Read(Document.Payload.Span, metadataSections.Value));
        _taskScenarios = new(() => Internal.Db1TaskScenarioReader.Read(Document.Payload.Span, metadataSections.Value));
        _referenceModels = new(() => Internal.Db1ReferenceModelReader.Read(metadataSections.Value));
        _referenceModelObjectIdentities = new(() => Internal.Db1ReferenceModelReader.ReadObjectIdentities(metadataSections.Value));
        _referenceModelObjectsByOwner = new(() => ReferenceModelObjectIdentities
            .Where(identity => identity.ReferenceModelId.HasValue)
            .ToLookup(identity => identity.ReferenceModelId.GetValueOrDefault()));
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

        _componentOwners = new(() => Internal.ComponentOwnership.Resolve(_objectsById));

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

    /// <summary>The active saved construction planning tasks in file order.</summary>
    public IReadOnlyList<Db1Task> Tasks => _tasks.Value;

    /// <summary>The active saved Task Manager scenarios in file order, including scenarios without tasks.</summary>
    public IReadOnlyList<Db1TaskScenario> TaskScenarios => _taskScenarios.Value;

    /// <summary>The active saved planning dependencies in file order.</summary>
    public IReadOnlyList<Db1TaskDependency> TaskDependencies => _taskDependencies.Value;

    /// <summary>The active saved work type objects in file order.</summary>
    public IReadOnlyList<Db1TaskWorkType> TaskWorkTypes => _taskWorkTypes.Value;

    /// <summary>The active saved references to external models in file order.</summary>
    public IReadOnlyList<Db1ReferenceModel> ReferenceModels => _referenceModels.Value;

    /// <summary>The saved reference object identities in table 75 order.</summary>
    public IReadOnlyList<Db1ReferenceModelObjectIdentity> ReferenceModelObjectIdentities => _referenceModelObjectIdentities.Value;

    /// <summary>Gets the saved object identities linked to the given reference model, in table 75 order.</summary>
    /// <param name="referenceModelId">The saved identifier of the reference model.</param>
    /// <returns>The matching objects, or an empty sequence when there are no resolved links.</returns>
    public IEnumerable<Db1ReferenceModelObjectIdentity> GetReferenceModelObjectIdentities(int referenceModelId) =>
        _referenceModelObjectsByOwner.Value[referenceModelId];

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

    /// <summary>The connections whose active table 6 records resolve uniquely, in object order.</summary>
    public IReadOnlyList<ModelConnection> Connections { get; internal init; } = [];

    /// <summary>The macro components with a recognized active table 37 record, in object order.</summary>
    public IReadOnlyList<ModelMacroComponent> MacroComponents { get; internal init; } = [];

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

    /// <summary>Resolves coaxial cylinders on the incoming legs of supported solid round polybeams,
    /// keyed by host part identifier.</summary>
    public IReadOnlyDictionary<int, ModelRoundPolybeamExtension> ResolveRoundPolybeamExtensions() =>
        Internal.StraightMemberFrameReader.ReadRoundPolybeamExtensions(Parts);

    /// <summary>Finds any model object by its integer identifier, or returns <c>null</c> if not found.</summary>
    public ModelObject? FindObject(int id) => _objectsById.GetValueOrDefault(id);

    /// <summary>Finds any model object by its GUID, or returns <c>null</c> if not found.</summary>
    public ModelObject? FindObject(Guid guid) => _objectsByGuid.GetValueOrDefault(guid);

    /// <summary>Finds a decoded connection by its integer identifier, or returns <c>null</c> if not found.</summary>
    public ModelConnection? FindConnection(int id) => FindObject(id) as ModelConnection;

    /// <summary>Finds a decoded macro component by its integer identifier, or returns <c>null</c> if not found.</summary>
    public ModelMacroComponent? FindMacroComponent(int id) => FindObject(id) as ModelMacroComponent;

    /// <summary>Finds the nearest decoded connection or macro component in the object's saved parent chain.</summary>
    /// <returns>The distinct ancestor, or null when none can be resolved.</returns>
    public ModelObject? FindOwningComponent(int id)
    {
        var owner = _componentOwners.Value.GetValueOrDefault(id);
        return owner?.Id == id ? null : owner;
    }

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
    /// <param name="includeProjectMetadata">Whether to include saved project information, phases, base points, reference models and planning data.</param>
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
    /// <param name="includeProjectMetadata">Whether to include saved project information, phases, base points, reference models and planning data.</param>
    public void WriteJson(Stream stream, bool indented, bool includeProjectMetadata) =>
        Internal.ModelJsonWriter.Write(this, stream, indented, includeProjectMetadata);

    /// <summary>Writes the decoded model as JSON using a <see cref="System.Text.Json.Utf8JsonWriter"/>.</summary>
    /// <param name="writer">The UTF-8 JSON writer.</param>
    public void WriteJson(System.Text.Json.Utf8JsonWriter writer) => WriteJson(writer, includeProjectMetadata: false);

    /// <summary>Writes the decoded model as JSON using a <see cref="System.Text.Json.Utf8JsonWriter"/>.</summary>
    /// <param name="writer">The UTF-8 JSON writer.</param>
    /// <param name="includeProjectMetadata">Whether to include saved project information, phases, base points, reference models and planning data.</param>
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
