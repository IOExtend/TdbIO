namespace TdbIO;

/// <summary>The placed base contours of a straight tapered section, in model millimetres.</summary>
/// <param name="StartReference">The first point of the stored reference axis.</param>
/// <param name="EndReference">The last point of the stored reference axis.</param>
/// <param name="Axis">The unit direction from start to end.</param>
/// <param name="StartContour">The start section in boundary order.</param>
/// <param name="EndContour">The end section in the same boundary order, with corresponding vertices.</param>
public readonly record struct ModelTaperedSectionGeometry(ModelVector3D StartReference, ModelVector3D EndReference,
    ModelVector3D Axis, IReadOnlyList<ModelVector3D> StartContour, IReadOnlyList<ModelVector3D> EndContour);
