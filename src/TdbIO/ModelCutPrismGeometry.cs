namespace TdbIO;

/// <summary>The outward-facing planes of a convex prism, in model coordinates.</summary>
/// <param name="SidePlanes">The lateral planes.</param>
/// <param name="StartPlane">The outward plane at the start face.</param>
/// <param name="EndPlane">The outward plane at the end face.</param>
public sealed record ModelCutPrismGeometry(IReadOnlyList<ModelCutBoundaryPlane> SidePlanes,
    ModelCutBoundaryPlane StartPlane, ModelCutBoundaryPlane EndPlane);

/// <summary>A boundary plane whose negative half-space contains the prism interior.</summary>
/// <param name="Origin">A point on the plane, in model millimetres.</param>
/// <param name="Normal">The outward unit normal.</param>
public readonly record struct ModelCutBoundaryPlane(ModelVector3D Origin, ModelVector3D Normal);
