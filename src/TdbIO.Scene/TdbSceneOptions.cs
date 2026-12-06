namespace TdbIO.Scene;

/// <summary>
/// Options for <see cref="TdbSceneReader"/>.
/// </summary>
public sealed class TdbSceneOptions
{
    /// <summary>
    /// The key of the scene model (<c>SceneModel.Key</c>), which with each element's <c>SourceId</c> forms the identity
    /// that may be stored outside the scene. Null uses the file name without directory, for example <c>model.db1</c>.
    /// Required when the model is converted from memory, where there is no file name. An empty key is invalid, and
    /// <see cref="TdbSceneReader"/> throws <see cref="ArgumentException"/> for it.
    /// </summary>
    public string? ModelKey { get; set; }

    /// <summary>Optional saved DB1 model views to convert into named scene viewpoints.</summary>
    public IReadOnlyList<ModelViewRow>? ModelViews { get; set; }

    /// <summary>Optional object group documents keyed by their exact saved model view filter name.</summary>
    public IReadOnlyDictionary<string, ObjectGroupDocument>? ModelViewFilters { get; set; }

    /// <summary>Optional single object representation applied to the entire converted model.</summary>
    public ObjectRepresentationDocument? ObjectRepresentation { get; set; }

    /// <summary>Optional named object groups used by the model-wide object representation.</summary>
    public IReadOnlyDictionary<string, ObjectGroupDocument>? RepresentationGroups { get; set; }

    /// <summary>Optional saved DB1 grid planes whose plan axes are included in the scene.</summary>
    public IReadOnlyList<GridPlaneGeometry>? GridPlanes { get; set; }

    /// <summary>Includes labeled axes from older reference caches when reference models are included. Default is false.</summary>
    public bool IncludeReferenceGridAxes { get; set; }

    /// <summary>Displays visible model parts at 50% opacity so their reinforcement is visible. Default is false.</summary>
    public bool TransparentParts { get; set; }

    /// <summary>
    /// Whether to include bolt groups in the scene hierarchy. Default is true. Part meshes are independent of this option.
    /// </summary>
    public bool IncludeBolts { get; set; } = true;

    /// <summary>
    /// Whether to include welds in the scene hierarchy. Default is true.
    /// </summary>
    public bool IncludeWelds { get; set; } = true;

    /// <summary>
    /// Whether to generate supported scene geometry, including bolt passage lines and weld reference segments. Default is true.
    /// </summary>
    public bool GenerateGeometry { get; set; } = true;

    /// <summary>Includes external reference models from their saved TrimBIM or older reference caches. Default is false.</summary>
    public bool IncludeReferenceModels { get; set; }

    /// <summary>Includes saved construction planning tasks and their scene elements. Default is false.</summary>
    public bool IncludeTaskSchedule { get; set; }

    /// <summary>Includes only the tasks of this saved scenario and enables schedule export. Zero selects tasks without a resolved scenario.</summary>
    public int? TaskScenarioId { get; set; }

    /// <summary>Optional work type catalog for the dates saved on individual task elements. Enables schedule export.</summary>
    public TaskWorkTypeCatalog? TaskWorkTypes { get; set; }

    /// <summary>
    /// Folder containing the reference model cache directory. Null uses the DB1 input folder.
    /// Supply a folder when reading references from an in-memory model.
    /// </summary>
    public string? ReferenceModelDirectory { get; set; }

    /// <summary>
    /// Reference object GUIDs visible in a caller-selected user settings file. Null includes all saved references.
    /// Use <see cref="ReferenceModelVisibility.ReadVisibleGuids(ReadOnlySpan{byte})"/> to read the file.
    /// </summary>
    public IReadOnlySet<Guid>? VisibleReferenceModelGuids { get; set; }

    /// <summary>Optional catalog for fixed section geometry and rectangular proxy dimensions by exact profile name.</summary>
    public ProfileCatalogDocument? ProfileCatalog { get; set; }

    /// <summary>Optional reinforcement catalog for actual diameters of supported bars and groups.</summary>
    public ReinforcementCatalog? ReinforcementCatalog { get; set; }

    /// <summary>Optional model options for supported plane-cut bars when a reinforcement catalog is supplied.</summary>
    public DbvDocument? ReinforcementModelOptions { get; set; }

    /// <summary>Optional shape catalog for item geometry by shape GUID.</summary>
    public ShapeCatalog? ShapeCatalog { get; set; }
}
