namespace TdbIO;

/// <summary>The end contours and outward normals of a tapered section after supported fittings.</summary>
/// <param name="Axis">The unit direction along the reference axis from start to end.</param>
/// <param name="StartContour">The start section in boundary order, in model millimetres.</param>
/// <param name="EndContour">The end section in the same order, with corresponding vertices.</param>
/// <param name="StartNormal">The outward unit normal to the start face.</param>
/// <param name="EndNormal">The outward unit normal to the end face.</param>
public readonly record struct ModelFittedTaperedSectionGeometry(ModelVector3D Axis,
    IReadOnlyList<ModelVector3D> StartContour, IReadOnlyList<ModelVector3D> EndContour,
    ModelVector3D StartNormal, ModelVector3D EndNormal);
