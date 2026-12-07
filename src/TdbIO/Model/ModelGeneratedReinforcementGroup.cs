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

    internal ModelReinforcementSubtype9Definition? StraightBarDefinition => Source?.StoredSubtype9Definition ??
        (Source is
        {
            HasAttachedLegSurfaceOrModifier: false,
            BarOffsetDefinition: { Elements8: [{ LegFacePlacement: { Offset: 0 } }] } definition,
        } ? definition : null);

    /// <summary>The class inherited from the source RebarSet when every linked modifier is resolved as an end detail or splitter.</summary>
    public int? Class => Source is { Class: int @class } source && source.ModifierIds.Count == source.RebarModifiers.Count
        ? @class : null;

    /// <summary>The saved extent from tables 136 and 52, when resolved.</summary>
    /// <remarks>The values use the stored coordinate frame. For a resolved source this is its local frame.</remarks>
    public ReinforcementGroupBounds? StoredBounds { get; internal set; }

    /// <summary>The distinct member identifiers from table 16 in file order, with their available details.</summary>
    public IReadOnlyList<ModelGeneratedReinforcementMember> Members { get; internal set; } = [];

    /// <summary>Resolves straight axes and their translations for the supported single-face arrangement.</summary>
    /// <returns>Axes in model millimetres, or null when the stored contour, spacing or cuts prevent resolution.</returns>
    public ModelGeneratedReinforcementAxes? ResolveStraightAxes() =>
        Internal.GeneratedReinforcementAxesReader.Read(this);

    /// <summary>Resolves the shared bent axis and translations of a supported generated U-shaped group.</summary>
    /// <param name="catalog">The catalog that supplies the actual diameter in millimetres.</param>
    /// <returns>The common path and its translations in model millimetres, or null for an unsupported layout.</returns>
    public ModelReinforcementBarGeometry? ResolveBentBarGeometry(ReinforcementCatalog? catalog) =>
        Internal.GeneratedReinforcementUPathReader.Read(this, catalog);

    /// <summary>Resolves a supported counted or explicitly offset profile from the source leg faces.</summary>
    /// <param name="catalog">The catalog that supplies the actual diameter in millimetres.</param>
    /// <returns>The common path and translations in model millimetres, or null for an unsupported layout.</returns>
    public ModelReinforcementBarGeometry? ResolveLegFaceBarGeometry(ReinforcementCatalog? catalog) =>
        Internal.GeneratedReinforcementLegFaceReader.Read(this, catalog);

    /// <summary>Resolves individual vertical bar axes from a supported planar RebarSet leg surface.</summary>
    /// <param name="catalog">The catalog that supplies the actual diameter in millimetres.</param>
    /// <param name="profileCatalog">The optional profile catalog for the surface parent's numeric cutters.</param>
    /// <returns>The vertical axes in model millimetres, or null for an unsupported layout or surface.</returns>
    public ModelGeneratedReinforcementGeometry? ResolveLegSurfaceBarGeometry(ReinforcementCatalog? catalog,
        ProfileCatalogDocument? profileCatalog = null) =>
        Internal.GeneratedReinforcementLegSurfaceReader.Read(this, catalog, profileCatalog, curved: false);

    /// <summary>Resolves individual vertical bar axes along supported curved RebarSet leg surfaces.</summary>
    /// <param name="catalog">The catalog that supplies the actual diameter in millimetres.</param>
    /// <param name="profileCatalog">The optional profile catalog for the surface parent's numeric cutters.</param>
    /// <returns>The vertical axes in model millimetres, or null if the guide or paired groups cannot be resolved.</returns>
    public ModelGeneratedReinforcementGeometry? ResolveCurvedLegSurfaceBarGeometry(ReinforcementCatalog? catalog,
        ProfileCatalogDocument? profileCatalog = null) =>
        Internal.GeneratedReinforcementLegSurfaceReader.Read(this, catalog, profileCatalog, curved: true);

    /// <summary>Resolves a translated straight-bar group between a wall step and its split end face.</summary>
    /// <param name="catalog">The catalog that supplies the actual bar diameter in millimetres.</param>
    /// <param name="profileCatalog">The optional profile catalog for numeric cutter profiles.</param>
    /// <returns>The shared path and its translations in model millimetres, or null for an unsupported layout.</returns>
    public ModelReinforcementBarGeometry? ResolveSplitLegSurfaceBarGeometry(ReinforcementCatalog? catalog,
        ProfileCatalogDocument? profileCatalog = null) =>
        Internal.GeneratedReinforcementLegSurfaceReader.ReadSplitWall(this, catalog, profileCatalog, staggered: false);

    /// <summary>Resolves a straight bar group on a wall with a supported staggered split at its curved continuation.</summary>
    /// <param name="catalog">The catalog that supplies the actual bar diameter in millimetres.</param>
    /// <param name="profileCatalog">The optional profile catalog for numeric cutter profiles.</param>
    /// <returns>The shared axis and translations in model millimetres, or null for an unsupported layout.</returns>
    public ModelReinforcementBarGeometry? ResolveStaggeredLegSurfaceBarGeometry(ReinforcementCatalog? catalog,
        ProfileCatalogDocument? profileCatalog = null) =>
        Internal.GeneratedReinforcementLegSurfaceReader.ReadSplitWall(this, catalog, profileCatalog, staggered: true);

    /// <summary>Resolves a translated circular bar group between a curved wall fitting and a staggered splitter.</summary>
    /// <param name="catalog">The catalog that supplies the actual bar diameter in millimetres.</param>
    /// <param name="profileCatalog">The optional profile catalog for numeric cutter profiles.</param>
    /// <returns>The shared arc and translations in model millimetres, or null for an unsupported layout.</returns>
    public ModelReinforcementBarGeometry? ResolveSplitCurvedLegSurfaceBarGeometry(ReinforcementCatalog? catalog,
        ProfileCatalogDocument? profileCatalog = null) =>
        Internal.GeneratedReinforcementLegSurfaceReader.ReadSplitArc(this, catalog, profileCatalog);

    /// <summary>Resolves supported split bars with a straight leg joined to a circular leg.</summary>
    /// <param name="catalog">The catalog that supplies the actual bar diameter in millimetres.</param>
    /// <param name="profileCatalog">The optional profile catalog for numeric cutter profiles.</param>
    /// <returns>The individual centerlines in model millimetres, or null for an unsupported layout.</returns>
    public ModelGeneratedReinforcementPaths? ResolveJoinedSplitLegSurfaceBarGeometry(ReinforcementCatalog? catalog,
        ProfileCatalogDocument? profileCatalog = null) =>
        Internal.GeneratedReinforcementLegSurfaceReader.ReadJoinedSplitWall(this, catalog, profileCatalog, nearLap: false);

    /// <summary>Resolves supported circular bars with a long straight leg on the near side of a staggered lap.</summary>
    /// <param name="catalog">The catalog that supplies the actual bar diameter in millimetres.</param>
    /// <param name="profileCatalog">The optional profile catalog for numeric cutter profiles.</param>
    /// <returns>The individual centerlines in model millimetres, or null for an unsupported layout.</returns>
    public ModelGeneratedReinforcementPaths? ResolveLappedSplitLegSurfaceBarGeometry(ReinforcementCatalog? catalog,
        ProfileCatalogDocument? profileCatalog = null) =>
        Internal.GeneratedReinforcementLegSurfaceReader.ReadJoinedSplitWall(this, catalog, profileCatalog, nearLap: true);

    /// <summary>Resolves straight axes between a supported staggered lap and a sloped wall cut.</summary>
    /// <param name="catalog">The catalog that supplies the actual bar diameter in millimetres.</param>
    /// <param name="profileCatalog">The optional profile catalog for numeric cutter profiles.</param>
    /// <returns>The individual axes in model millimetres, or null for an unsupported layout.</returns>
    public ModelGeneratedReinforcementGeometry? ResolveCutStaggeredLegSurfaceBarGeometry(ReinforcementCatalog? catalog,
        ProfileCatalogDocument? profileCatalog = null) =>
        Internal.GeneratedReinforcementLegSurfaceReader.ReadCutStaggeredWall(this, catalog, profileCatalog);

    /// <summary>Resolves supported U-shaped bars at the split end of a wall.</summary>
    /// <param name="catalog">The catalog that supplies the actual bar diameter in millimetres.</param>
    /// <param name="profileCatalog">The optional profile catalog for numeric cutter profiles.</param>
    /// <returns>The individual centerlines in model millimetres, or null for an unsupported layout.</returns>
    public ModelGeneratedReinforcementPaths? ResolveSplitEndLoopGeometry(ReinforcementCatalog? catalog,
        ProfileCatalogDocument? profileCatalog = null) =>
        Internal.GeneratedReinforcementLegSurfaceReader.ReadSplitEndLoops(this, catalog, profileCatalog);

    /// <summary>Resolves supported hooked stirrups at radial stations along a circular guide.</summary>
    /// <remarks>The closing hook at the transition to the straight continuation uses the radial construction as an approximation.</remarks>
    /// <param name="catalog">The catalog that supplies the actual bar diameter in millimetres.</param>
    /// <param name="profileCatalog">The optional profile catalog for numeric cutter profiles.</param>
    /// <returns>The supported centerlines in guide order and model millimetres, or null for an unsupported group.</returns>
    public ModelGeneratedReinforcementPaths? ResolveCurvedHookedStirrupGeometry(ReinforcementCatalog? catalog,
        ProfileCatalogDocument? profileCatalog = null) =>
        Internal.GeneratedReinforcementLegSurfaceReader.ReadCurvedStirrups(this, catalog, profileCatalog);

    /// <summary>Resolves individual bar paths along a supported circular guide through stored RebarSet leg faces.</summary>
    /// <param name="catalog">The catalog that supplies the actual diameter in millimetres.</param>
    /// <returns>Bar paths in increasing guide station and model millimetres, or null for an unsupported layout.</returns>
    public ModelGeneratedReinforcementPaths? ResolveFacetedGuideBarGeometry(ReinforcementCatalog? catalog) =>
        Internal.GeneratedReinforcementFacetedGuideReader.Read(this, catalog);

    /// <summary>Resolves circular bar centerlines on a supported stored leg face with three transverse guides.</summary>
    /// <param name="catalog">The catalog that supplies the actual diameter in millimetres.</param>
    /// <returns>Bar paths in primary guide order and model millimetres, or null for an unsupported layout.</returns>
    public ModelGeneratedReinforcementPaths? ResolveCurvedLegFaceBarGeometry(ReinforcementCatalog? catalog) =>
        Internal.GeneratedReinforcementFacetedGuideReader.ReadCurvedFace(this, catalog);

    /// <summary>Resolves a translated rectangular stirrup with supported end-detail hooks.</summary>
    /// <param name="catalog">The catalog that supplies the actual diameter in millimetres.</param>
    /// <param name="profileCatalog">The optional catalog for numeric cutter profiles on related surfaces.</param>
    /// <returns>The shared path and translations in model millimetres, or null for an unsupported layout.</returns>
    public ModelReinforcementBarGeometry? ResolveHookedStirrupGeometry(ReinforcementCatalog? catalog,
        ProfileCatalogDocument? profileCatalog = null) =>
        Internal.GeneratedReinforcementHookedStirrupReader.Read(this, catalog, profileCatalog);

    /// <summary>Resolves individual straight axes with one supported plane cut at the lower end.</summary>
    /// <param name="modelOptions">The matching model's EnvModelOptions document with side cover and straight-bar rounding.</param>
    /// <param name="actualDiameter">The actual bar diameter in millimetres.</param>
    /// <returns>Axes in guide order and model millimetres, or null when the cut or options are unsupported.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="actualDiameter"/> is nonpositive or nonfinite.</exception>
    public IReadOnlyList<ModelStraightReinforcementAxis>? ResolvePlaneCutAxes(DbvDocument modelOptions, double actualDiameter) =>
        Internal.GeneratedReinforcementAxesReader.ReadPlaneCutAxes(this, modelOptions, actualDiameter);

    /// <summary>Resolves supported generated bar geometry with an exact grade and size match in the supplied catalog.</summary>
    /// <param name="catalog">The catalog that supplies the actual diameter in millimetres.</param>
    /// <param name="modelOptions">The matching model's options, required to resolve a supported plane cut.</param>
    /// <returns>Translated or individually cut straight axes with their actual diameter, when resolved.</returns>
    public ModelGeneratedReinforcementGeometry? ResolveBarGeometry(ReinforcementCatalog? catalog, DbvDocument? modelOptions = null)
    {
        if (catalog is null || StraightBarDefinition?.Attributes is not { Text12: { } grade, Text16: { } size } ||
            !catalog.TryGetActualDiameter(grade, size, out double diameter))
            return null;
        if (ResolveStraightAxes() is { } translated)
            return new ModelGeneratedReinforcementGeometry(grade, size, diameter, translated, []);
        return modelOptions != null && ResolvePlaneCutAxes(modelOptions, diameter) is { } axes
            ? new ModelGeneratedReinforcementGeometry(grade, size, diameter, null, axes)
            : null;
    }
}

/// <summary>Supported straight bar geometry for a generated reinforcement group.</summary>
/// <param name="Grade">The stored grade matched in the supplied catalog.</param>
/// <param name="Size">The stored size matched in the supplied catalog.</param>
/// <param name="ActualDiameter">The actual bar diameter in millimetres.</param>
/// <param name="TranslatedAxes">The common axis and bar positions for a translated group, when applicable.</param>
/// <param name="CutAxes">The individual axes from plane cuts or from leg surfaces, when applicable.</param>
public sealed record ModelGeneratedReinforcementGeometry(string Grade, string Size, double ActualDiameter,
    ModelGeneratedReinforcementAxes? TranslatedAxes, IReadOnlyList<ModelStraightReinforcementAxis> CutAxes);

/// <summary>Individual centerlines of a generated reinforcement group.</summary>
/// <param name="Grade">The stored grade matched in the supplied catalog.</param>
/// <param name="Size">The stored size matched in the supplied catalog.</param>
/// <param name="ActualDiameter">The actual bar diameter in millimetres.</param>
/// <param name="Paths">The centerlines in guide order and model millimetres.</param>
public sealed record ModelGeneratedReinforcementPaths(string Grade, string Size, double ActualDiameter,
    IReadOnlyList<ModelReinforcementPath> Paths);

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
public readonly record struct ModelGeneratedReinforcementMember(int Id, Guid? Guid, ReinforcementNumberingRow? Numbering)
{
    /// <summary>The saved destination identifier of a type-99 relationship, when unambiguous.</summary>
    /// <remarks>Zero records an unassigned member. A null value means the assignment could not be read.</remarks>
    public int? StoredPourObjectId { get; internal init; }
}
