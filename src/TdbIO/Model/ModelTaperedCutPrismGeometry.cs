namespace TdbIO;

/// <summary>The outward planes and end contour of a rectangular tapered tool.</summary>
/// <param name="Prism">The half-spaces bounding the tool in model millimetres.</param>
/// <param name="EndContour">The end contour after any alignment to the contact plane, in boundary order and model millimetres.</param>
public sealed record ModelTaperedCutPrismGeometry(ModelCutPrismGeometry Prism, IReadOnlyList<ModelVector3D> EndContour);
