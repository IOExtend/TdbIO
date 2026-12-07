namespace TdbIO;

/// <summary>A reinforcement object, including single bars, groups, meshes and strands.</summary>
public sealed class ModelReinforcement : ModelObject
{
    internal const int TypeCode = 47;

    internal ModelReinforcement(ObjectRow row, int phase, ReinforcementNumberingRow? numbering,
        IReadOnlyDictionary<string, string>? stringAttributes, IReadOnlyDictionary<string, double>? numericAttributes)
        : base(row.Id, row.Guid, row.Type, row.Subtype, phase, row.ParentId > 0 ? row.ParentId : null,
            row.AssemblyId > 0 ? row.AssemblyId : null, stringAttributes, numericAttributes)
    {
        Numbering = numbering;
    }

    /// <summary>The numbering entry linked to this object, when present.</summary>
    public ReinforcementNumberingRow? Numbering { get; }

    /// <summary>The stored Tekla class of a supported bar, group, mesh or RebarSet, when its attribute row is available.</summary>
    public int? Class { get; internal set; }

    /// <summary>The stored reference vertices in model coordinates, in millimetres and in file order.
    /// A reinforcement group can use this path as the basis for several bars.</summary>
    public IReadOnlyList<ModelVector3D> ReferencePath { get; internal set; } = [];

    /// <summary>The stored reinforcing steel grade, when present.</summary>
    public string? Grade { get; internal set; }

    /// <summary>The stored size label used to look up the reinforcement in a catalog, when present.</summary>
    public string? Size { get; internal set; }

    /// <summary>Stored internal bend radii, in millimetres and in file order.</summary>
    public IReadOnlyList<double> BendRadii { get; internal set; } = [];

    /// <summary>The two stored hook entries in file order, including all-zero entries. Empty if unavailable.</summary>
    public IReadOnlyList<ReinforcementHook> Hooks { get; internal set; } = [];

    /// <summary>Whether the stored path and settings describe a straight single bar with plain ends.</summary>
    public bool IsStraightBar { get; internal set; }

    internal bool HasRoundEndedUDefinition { get; set; }

    internal bool HasPlainBendDefinition { get; set; }

    internal Internal.ReinforcementStirrup? Stirrup { get; set; }

    internal Internal.ReinforcementCoveredElbow? CoveredElbow { get; set; }

    internal ModelVector3D? PolylineReferenceNormal { get; set; }

    internal bool HasAttachedLegSurfaceOrModifier => LegSurfaceIds.Count > 0 || ModifierIds.Count > 0;

    internal Internal.ReinforcementBentMesh? BentMesh { get; set; }

    /// <summary>The stored dimensions and spacing of a supported bent mesh, when present.</summary>
    public ModelReinforcementMeshDefinition? MeshDefinition => BentMesh?.Definition;

    /// <summary>Resolves both families of a supported bent mesh using the actual catalog diameters.</summary>
    /// <param name="catalog">The catalog used to match the stored grade and both size labels.</param>
    /// <returns>The bar axes, or null when the layout or catalog diameters cannot be resolved.</returns>
    public ModelReinforcementMeshGeometry? ResolveMeshGeometry(ReinforcementCatalog? catalog) =>
        BentMesh?.Resolve(this, catalog);

    /// <summary>Builds a supported bent centerline using the actual diameter in millimetres.
    /// For a group, apply the translations from <see cref="GroupPlacement"/> to this reference centerline.</summary>
    /// <returns>The bent path, or <see langword="null"/> when its layout or dimensions are unsupported.</returns>
    public ModelReinforcementPath? GetBentPath(double actualDiameter) =>
        Internal.ReinforcementBendPath.Create(this, actualDiameter);

    /// <summary>Resolves a supported bar section, centerline and any group translations in model millimetres.</summary>
    /// <param name="catalog">The catalog used to match the exact stored grade and size.</param>
    /// <returns>The geometry, or null when the diameter, layout or plane operations are unresolved.</returns>
    public ModelReinforcementBarGeometry? ResolveBarGeometry(ReinforcementCatalog? catalog)
    {
        if (catalog is null || this is not { PlaneOperations.Count: 0, Grade: { } grade, Size: { } size } ||
            !catalog.TryGetActualDiameter(grade, size, out double diameter))
            return null;

        if (Subtype == 1 && ReferencePath.Count == 2 && Splices.Count > 0)
        {
            if (Internal.StraightReinforcementLayoutReader.Resolve(this, diameter) is not { } layout)
                return null;
            var first = layout.First;
            var offset = new ModelVector3D(layout.Last.Start.X - first.Start.X, layout.Last.Start.Y - first.Start.Y,
                layout.Last.Start.Z - first.Start.Z);
            return new(grade, size, diameter, new([first.Start, first.End], []), new(layout.BarCount, offset));
        }

        ModelReinforcementPath? path;
        if ((IsStraightBar || StraightGroup is not null) && ReferencePath is [var start, var end])
        {
            var direction = new ModelVector3D(end.X - start.X, end.Y - start.Y, end.Z - start.Z);
            path = direction.Unit() is null ? null : new([start, end], []);
        }
        else
        {
            path = GetBentPath(diameter);
        }

        return path is null ? null : new(grade, size, diameter, path, GroupPlacement);
    }

    /// <summary>The stored distribution inputs, when present for the reinforcement group.</summary>
    public ReinforcementDistribution? Distribution { get; internal set; }

    internal Internal.StraightReinforcementLayout? StraightLayout { get; set; }

    /// <summary>Resolves the individual straight axes of a supported variable-length group in model millimetres.</summary>
    /// <param name="catalog">The catalog used to match the exact stored grade and size.</param>
    /// <returns>The geometry, or null when the catalog, layout or splices cannot be resolved.</returns>
    public ModelVariableReinforcementGeometry? ResolveVariableBarGeometry(ReinforcementCatalog? catalog)
    {
        if (catalog is null || this is not { ReferencePath.Count: 4, Grade: { } grade, Size: { } size } ||
            !catalog.TryGetActualDiameter(grade, size, out double diameter) ||
            Internal.StraightReinforcementLayoutReader.Resolve(this, diameter) is not { } layout)
            return null;
        return new(grade, size, diameter, layout.BarCount, layout.First, layout.Last);
    }

    /// <summary>The resolved bar translations for supported groups with explicitly stored intervals.</summary>
    public IReadOnlyList<ModelVector3D> ExactSpacingOffsets => PlaneOperations.Count == 0 ? ExactSpacingCandidates : [];

    internal IReadOnlyList<ModelVector3D> ExactSpacingCandidates { get; set; } = [];

    /// <summary>The translations of a supported reinforcement group without plane operations.</summary>
    public ModelReinforcementGroupPlacement? GroupPlacement =>
        PlaneOperations.Count == 0 &&
        (Distribution?.SpacingModeCode != ReinforcementDistribution.FlexibleEnds && CoveredElbow is null &&
            Stirrup is null && PolylineReferenceNormal is null ||
            StoredPlaneOperationCount == 0)
            ? GroupPlacementCandidate : null;

    internal ModelReinforcementGroupPlacement? GroupPlacementCandidate { get; set; }

    /// <summary>The resolved positions of a supported straight group without plane operations.</summary>
    public ModelStraightReinforcementGroup? StraightGroup => PlaneOperations.Count == 0 ? StraightGroupCandidate : null;

    internal ModelStraightReinforcementGroup? StraightGroupCandidate { get; set; }

    /// <summary>The stored host identifier, when an unambiguous host relationship is present.</summary>
    public int? HostId { get; internal set; }

    /// <summary>The host object resolved from <see cref="HostId"/>, when it is in the model.</summary>
    public ModelObject? Host { get; internal set; }

    /// <summary>The assembly resolved from the saved assembly identifier, when it is in the model.</summary>
    public ModelAssembly? Assembly { get; internal set; }

    /// <summary>The active splices that reference this reinforcement as either operand.</summary>
    public IReadOnlyList<ModelReinforcementSplice> Splices { get; internal set; } = [];

    /// <summary>The stored definition for a supported type-47, subtype-9 layout, when present.</summary>
    public ModelReinforcementSubtype9Definition? StoredSubtype9Definition { get; internal set; }

    /// <summary>The saved depth and endpoint offsets in millimetres for a supported RebarSet record.</summary>
    public ReinforcementBarOffsets? StoredBarOffsets { get; internal set; }

    internal ModelReinforcementSubtype9Definition? BarOffsetDefinition { get; set; }

    /// <summary>The two association lists of a type-47, subtype-9 object, when a table 145 row is present.</summary>
    public ReinforcementSubtype9Associations? StoredSubtype9Associations { get; internal set; }

    /// <summary>The resolved subtype-9 objects from the saved RebarSet association list, in list order.</summary>
    public IReadOnlyList<ModelReinforcement> RelatedRebarSets { get; internal set; } = [];

    /// <summary>The resolved parts from the saved RebarSet association list, in list order.</summary>
    public IReadOnlyList<ModelPart> AssociatedRebarSetParts { get; internal set; } = [];

    /// <summary>The generated reinforcement groups with a unique stored link to this source.</summary>
    public IReadOnlyList<ModelGeneratedReinforcementGroup> GeneratedGroups { get; internal set; } = [];

    /// <summary>The targets of active RebarSet leg-surface relationships, in relation row order.</summary>
    public IReadOnlyList<int> LegSurfaceIds { get; internal set; } = [];

    internal IReadOnlyList<ModelRebarLegSurface> LegSurfaces { get; set; } = [];

    /// <summary>The targets of active RebarSet modifier relationships, in relation row order.</summary>
    public IReadOnlyList<int> ModifierIds { get; internal set; } = [];
    internal IReadOnlyList<ModelRebarModifier> RebarModifiers { get; set; } = [];
}

/// <summary>The stored dimensions of a reinforcing bar hook.</summary>
/// <param name="AngleDegrees">The signed hook angle in degrees.</param>
/// <param name="InnerRadius">The internal bend radius in millimetres.</param>
/// <param name="StraightLength">The length of the straight leg in millimetres.</param>
public readonly record struct ReinforcementHook(double AngleDegrees, double InnerRadius, double StraightLength);
