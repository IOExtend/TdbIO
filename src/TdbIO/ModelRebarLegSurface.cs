namespace TdbIO;

/// <summary>A stored type-97, subtype-1 RebarSet leg surface.</summary>
public sealed class ModelRebarLegSurface : ModelObject
{
    internal const int TypeCode = 97;

    internal ModelRebarLegSurface(ObjectRow row, int phase,
        IReadOnlyDictionary<string, string>? stringAttributes, IReadOnlyDictionary<string, double>? numericAttributes)
        : base(row.Id, row.Guid, row.Type, row.Subtype, phase, row.ParentId > 0 ? row.ParentId : null,
            row.AssemblyId > 0 ? row.AssemblyId : null, stringAttributes, numericAttributes)
    {
    }

    /// <summary>The stored identifier of the part whose solid defines the surface, when present.</summary>
    public int? ParentPartId { get; internal set; }

    /// <summary>The resolved parent part, when present in the model.</summary>
    public ModelPart? ParentPart { get; internal set; }

    /// <summary>The stored reinforcement layer number, when present.</summary>
    public int? LayerNumber { get; internal set; }

    /// <summary>The stored face selector identifier, when present.</summary>
    public int? PickId { get; internal set; }

    /// <summary>The face selector in the parent part's coordinate system, when the selector row resolves.</summary>
    public RebarLegSurfacePick? StoredPick { get; internal set; }

    /// <summary>Resolves the picked planar face of a supported straight rectangular parent, including its cuts.</summary>
    /// <param name="profileCatalog">An optional catalog used to resolve numerically named cut operand profiles.</param>
    /// <returns>The boundary in model millimetres, or null if the pick or the face cannot be resolved.</returns>
    public ModelRebarLegSurfaceContour? ResolvePlanarContour(ProfileCatalogDocument? profileCatalog = null) =>
        ParentPart is { } part && ResolveModelPick() is { } pick
            ? Internal.RebarLegSurfaceGeometryReader.ReadPlanar(part, pick, profileCatalog)
            : null;

    /// <summary>Resolves the picked planar face or the ordered faces of a supported curved side, including their cuts.</summary>
    /// <param name="profileCatalog">An optional catalog used to resolve numerically named cut operand profiles.</param>
    /// <returns>The face contours in model millimetres. Empty if the stored pick or supported geometry cannot be resolved.</returns>
    public IReadOnlyList<ModelRebarLegSurfaceContour> ResolveContours(ProfileCatalogDocument? profileCatalog = null)
    {
        if (ParentPart is not { } part || ResolveModelPick() is not { } pick)
            return [];
        if (part.PolybeamPath is not null)
            return Internal.RebarLegSurfaceGeometryReader.ReadCurved(part, pick, profileCatalog);
        return Internal.RebarLegSurfaceGeometryReader.ReadPlanar(part, pick, profileCatalog) is { } contour
            ? Array.AsReadOnly(new[] { contour }) : [];
    }

    /// <summary>Transforms the face selector to model coordinates using the stored parent frame.</summary>
    /// <returns>The point in model millimetres and the unit normal, or null when the selector or frame is unavailable.</returns>
    public RebarLegSurfacePick? ResolveModelPick()
    {
        const double directionTolerance = 1e-8;
        if (StoredPick is not { } pick || ParentPart?.LocalFrame is not { } frame ||
            frame.Axes.FirstDirection.Unit() is not { } x || frame.Axes.SecondDirection.Unit() is not { } y ||
            Math.Abs(x.Dot(y)) > directionTolerance || x.Cross(y).Unit() is not { } z ||
            pick.Normal.Unit() is not { } localNormal)
            return null;

        var placement = new ModelShapePlacement(frame.Origin, x, z.Cross(x), z);
        var point = placement.ToModelPoint(pick.Point);
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y) || !double.IsFinite(point.Z))
            return null;

        return new(point, placement.ToModelDirection(localNormal));
    }
}

/// <summary>A point and normal used to select the parent part's face.</summary>
/// <param name="Point">The point in millimetres.</param>
/// <param name="Normal">The normal in the same coordinate system.</param>
public readonly record struct RebarLegSurfacePick(ModelVector3D Point, ModelVector3D Normal);

/// <summary>The contour of a picked planar face of a RebarSet surface parent.</summary>
/// <param name="Normal">The outward unit normal in model coordinates.</param>
/// <param name="OuterBoundary">The vertices of the outer loop, counterclockwise as seen from outside.</param>
/// <param name="Holes">The clockwise inner loops, when the face has holes.</param>
public sealed record ModelRebarLegSurfaceContour(ModelVector3D Normal, IReadOnlyList<ModelVector3D> OuterBoundary,
    IReadOnlyList<IReadOnlyList<ModelVector3D>> Holes);
