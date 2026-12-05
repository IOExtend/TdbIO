namespace TdbIO;

/// <summary>A stored solid operation linking a target part to the part that supplies the operand geometry.</summary>
/// <param name="Relation">The active relationship row from table 16.</param>
/// <param name="Operand">The linked part record with its profile, axes and any stored contour.</param>
public sealed record ModelPartGeometryOperation(RelationRow Relation, ModelPart Operand)
{
    /// <summary>Whether the relationship represents a part cut.</summary>
    public bool IsCut => Relation.Type == 11 || IsBevelCut;

    /// <summary>Whether this relationship uses a decoded triangular prismatic bevel cutter.</summary>
    public bool IsBevelCut => Relation.Type == 39 &&
        Operand is { Type: 39, Subtype: 1, CenteredPlateGeometry: { Arcs.Count: 0, NegativeFace.Count: 3 } };

    /// <summary>Whether the part cut uses a decoded polygonal BL operand.</summary>
    public bool IsPolygonalContourCut => Relation.Type == 11 && Operand.CenteredPlateGeometry is not null &&
        Operand.Profile.StartsWith("BL", StringComparison.OrdinalIgnoreCase);

    /// <summary>Resolves the two original faces of a supported contour cut operand in model millimetres.</summary>
    /// <param name="profileCatalog">An optional catalog used to resolve an otherwise ambiguous numeric profile.</param>
    /// <returns>The placed tool, or null when the relationship or tool geometry is unsupported.</returns>
    public ModelPlateGeometry? ResolveContourCutGeometry(ProfileCatalogDocument? profileCatalog = null) =>
        Relation.Type == 11 ? Operand.GetCenteredPlateGeometry(profileCatalog) : null;

    /// <summary>Resolves the bounded prism of a supported straight rectangular cut or triangular bevel.</summary>
    /// <returns>Outward planes in model millimetres, or null when the operation is unsupported.</returns>
    public ModelCutPrismGeometry? ResolveFiniteCutPrismGeometry() =>
        IsBevelCut ? Operand.CenteredPlateGeometry?.ResolveConvexPrismGeometry() :
        Relation.Type == 11 && Operand.ResolveRectangularCutGeometry() is { } rectangle
            ? Internal.CutPrismReader.Read(rectangle) : null;

    /// <summary>Resolves a supported finite solid round tool in model millimetres.</summary>
    /// <returns>The saved circular section and placed end centers, or null for an unsupported operation or placement.</returns>
    public ModelRoundMemberGeometry? ResolveRoundCutGeometry() =>
        Relation.Type == 11 ? Internal.StraightMemberFrameReader.ReadRoundCut(Operand) : null;

    /// <summary>Resolves a centered catalog I-section tool with supported perpendicular end fittings.</summary>
    /// <returns>The placed cutting section, in model millimetres, or null for an unsupported operation.</returns>
    public ModelISectionMemberGeometry? ResolveISectionCutGeometry(ProfileCatalogDocument? profileCatalog) =>
        Relation.Type == 11 ? Internal.StraightMemberFrameReader.ReadISectionCut(Operand, profileCatalog) : null;

    /// <summary>Resolves the filled outer sweep of a supported hollow round polybeam used as a cut operand.</summary>
    /// <returns>The sweep and its saved trimming planes in model millimetres, or null for an unsupported tool.</returns>
    public ModelRoundPolybeamCutGeometry? ResolveRoundPolybeamCutGeometry()
    {
        if (Relation.Type != 11 || Operand is not { Type: 11, Subtype: 2, GeometryOperations.Count: 0 } ||
            Operand.StoredPlaneOperationCount != Operand.PlaneOperations.Count ||
            Operand.PlaneOperations.Any(operation => operation.IsFitting) ||
            Operand.ResolveRoundPolybeamGeometry() is not { } sweep)
            return null;
        var planes = Operand.PlaneOperations.Select(operation =>
            new ModelCutBoundaryPlane(operation.Origin, operation.Normal)).ToList().AsReadOnly();
        return new(sweep with { Section = sweep.Section with { InnerDiameter = 0 } }, planes);
    }

    /// <summary>Intersects a straight-edged contour tool with both face planes of the target plate.</summary>
    /// <param name="plate">The target plate whose face planes are intersected.</param>
    /// <returns>The tool contour and its shift before clipping to the plate perimeter, or null when the
    /// explicitly decoded tool does not cross both face planes.</returns>
    public ModelPlateThroughCutGeometry? ResolvePlateThroughCutGeometry(ModelPlateGeometry plate) =>
        ResolvePlateThroughCutGeometry(plate, null);

    /// <summary>Intersects a straight-edged contour tool with both face planes of the target plate.</summary>
    /// <param name="plate">The target plate whose face planes are intersected.</param>
    /// <param name="profileCatalog">An optional catalog used to resolve an otherwise ambiguous numeric profile.</param>
    /// <returns>The cut contour and its shift, or null when the tool does not cross both face planes.</returns>
    public ModelPlateThroughCutGeometry? ResolvePlateThroughCutGeometry(ModelPlateGeometry plate,
        ProfileCatalogDocument? profileCatalog)
    {
        ArgumentNullException.ThrowIfNull(plate);
        return ResolveContourCutGeometry(profileCatalog) is { Arcs.Count: 0 } cutter
            ? Internal.PlateThroughCutReader.Read(plate, cutter)
            : null;
    }
}
