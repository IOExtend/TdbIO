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
