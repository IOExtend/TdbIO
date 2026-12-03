namespace TdbIO;

/// <summary>The intersection of a straight-sided tool with the two face planes of a plate.</summary>
/// <param name="PositiveFaceContour">The unclipped tool boundary on the positive face, in model millimetres.</param>
/// <param name="InPlaneShiftToNegativeFace">The in-plane displacement in millimetres from the positive-face contour
/// to the negative-face contour after translating along the plate normal. Null for a normal cut.</param>
public sealed record ModelPlateThroughCutGeometry(IReadOnlyList<ModelVector3D> PositiveFaceContour,
    ModelVector3D? InPlaneShiftToNegativeFace);
