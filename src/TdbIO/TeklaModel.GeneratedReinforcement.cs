namespace TdbIO;

public sealed partial class TeklaModel
{
    /// <summary>Resolves supported generated reinforcement geometry in model millimetres.</summary>
    /// <param name="catalog">The catalog that supplies actual bar diameters.</param>
    /// <param name="modelOptions">The matching model's options for supported plane cuts.</param>
    /// <param name="profileCatalog">An optional catalog for profiles of cutting tools.</param>
    /// <returns>The basic straight groups first, followed by the supported shared paths, individual axes and individual paths.</returns>
    public IEnumerable<ModelResolvedGeneratedReinforcement> ResolveGeneratedReinforcementGeometry(ReinforcementCatalog? catalog,
        DbvDocument? modelOptions = null, ProfileCatalogDocument? profileCatalog = null)
    {
        if (catalog is null) return [];

        return StraightGroups()
            .Concat(SharedPaths(group => group.ResolveBentBarGeometry(catalog)))
            .Concat(SharedPaths(group => group.ResolveLegFaceBarGeometry(catalog)))
            .Concat(IndividualAxes(group => group.ResolveLegSurfaceBarGeometry(catalog, profileCatalog)))
            .Concat(IndividualAxes(group => group.ResolveCurvedLegSurfaceBarGeometry(catalog, profileCatalog)))
            .Concat(IndividualPaths(group => group.ResolveFacetedGuideBarGeometry(catalog)))
            .Concat(IndividualPaths(group => group.ResolveCurvedLegFaceBarGeometry(catalog)))
            .Concat(SharedPaths(group => group.ResolveHookedStirrupGeometry(catalog, profileCatalog)).OrderBy(IsObliqueHookedGuide))
            .Concat(SharedPaths(group => group.ResolveSplitLegSurfaceBarGeometry(catalog, profileCatalog)))
            .Concat(SharedPaths(group => group.ResolveSplitCurvedLegSurfaceBarGeometry(catalog, profileCatalog)))
            .Concat(SharedPaths(group => group.ResolveStaggeredLegSurfaceBarGeometry(catalog, profileCatalog)))
            .Concat(IndividualPaths(group => group.ResolveJoinedSplitLegSurfaceBarGeometry(catalog, profileCatalog)))
            .Concat(IndividualPaths(group => group.ResolveLappedSplitLegSurfaceBarGeometry(catalog, profileCatalog)))
            .Concat(IndividualAxes(group => group.ResolveCutStaggeredLegSurfaceBarGeometry(catalog, profileCatalog)))
            .Concat(IndividualPaths(group => group.ResolveSplitEndLoopGeometry(catalog, profileCatalog)))
            .Concat(IndividualPaths(group => group.ResolveCurvedHookedStirrupGeometry(catalog, profileCatalog)));

        IEnumerable<ModelResolvedGeneratedReinforcement> StraightGroups()
        {
            foreach (var group in GeneratedReinforcementGroups)
                if (group.ResolveBarGeometry(catalog, modelOptions) is { } geometry)
                    yield return new ModelResolvedGeneratedReinforcement.StraightGroup(group, geometry);
        }

        IEnumerable<ModelResolvedGeneratedReinforcement.SharedPath> SharedPaths(
            Func<ModelGeneratedReinforcementGroup, ModelReinforcementBarGeometry?> resolve)
        {
            foreach (var group in GeneratedReinforcementGroups)
                if (resolve(group) is { } geometry)
                    yield return new ModelResolvedGeneratedReinforcement.SharedPath(group, geometry);
        }

        IEnumerable<ModelResolvedGeneratedReinforcement> IndividualAxes(
            Func<ModelGeneratedReinforcementGroup, ModelGeneratedReinforcementGeometry?> resolve)
        {
            foreach (var group in GeneratedReinforcementGroups)
                if (resolve(group) is { } geometry)
                    yield return new ModelResolvedGeneratedReinforcement.IndividualAxes(group, geometry);
        }

        IEnumerable<ModelResolvedGeneratedReinforcement> IndividualPaths(
            Func<ModelGeneratedReinforcementGroup, ModelGeneratedReinforcementPaths?> resolve)
        {
            foreach (var group in GeneratedReinforcementGroups)
                if (resolve(group) is { } geometry)
                    yield return new ModelResolvedGeneratedReinforcement.IndividualPaths(group, geometry);
        }
    }

    private static bool IsObliqueHookedGuide(ModelResolvedGeneratedReinforcement.SharedPath result)
    {
        if (result.Geometry.Placement is not { } placement ||
            result.Group.Source?.StoredSubtype9Definition?.StoredFrame is not { } frame ||
            placement.LastOffset.Unit() is not { } guide || frame.AxisX.Unit() is not { } axis)
            return false;
        var cross = guide.Cross(axis);
        return cross.Dot(cross) > 1e-12;
    }
}

/// <summary>A resolved set of centerlines belonging to a saved generated reinforcement group.</summary>
/// <param name="Group">The group in the source model.</param>
public abstract record ModelResolvedGeneratedReinforcement(ModelGeneratedReinforcementGroup Group)
{
    /// <summary>The basic straight layout along a guide, including supported plane-cut axes.</summary>
    /// <param name="Group">The group in the source model.</param>
    /// <param name="Geometry">The centerline with translations or the individual cut axes.</param>
    public sealed record StraightGroup(ModelGeneratedReinforcementGroup Group, ModelGeneratedReinforcementGeometry Geometry)
        : ModelResolvedGeneratedReinforcement(Group);

    /// <summary>One centerline shared by the bars of the layout.</summary>
    /// <param name="Group">The group in the source model.</param>
    /// <param name="Geometry">The common centerline and any translations.</param>
    public sealed record SharedPath(ModelGeneratedReinforcementGroup Group, ModelReinforcementBarGeometry Geometry)
        : ModelResolvedGeneratedReinforcement(Group);

    /// <summary>Individual straight axes resolved against leg surfaces and their cuts.</summary>
    /// <param name="Group">The group in the source model.</param>
    /// <param name="Geometry">The individual axes in <see cref="ModelGeneratedReinforcementGeometry.CutAxes"/>.</param>
    public sealed record IndividualAxes(ModelGeneratedReinforcementGroup Group, ModelGeneratedReinforcementGeometry Geometry)
        : ModelResolvedGeneratedReinforcement(Group);

    /// <summary>A centerline for each resolved bar.</summary>
    /// <param name="Group">The group in the source model.</param>
    /// <param name="Geometry">The individual centerlines in guide order.</param>
    public sealed record IndividualPaths(ModelGeneratedReinforcementGroup Group, ModelGeneratedReinforcementPaths Geometry)
        : ModelResolvedGeneratedReinforcement(Group);
}
