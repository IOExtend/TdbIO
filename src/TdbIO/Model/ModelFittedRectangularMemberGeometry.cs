namespace TdbIO;

/// <summary>The end contours and outward normals of a straight rectangular part with accepted end fittings.</summary>
/// <param name="Axis">The unit direction along the reference axis from start to end.</param>
/// <param name="StartContour">The four corners of the start face, in model millimetres.</param>
/// <param name="EndContour">The four corners of the end face, in the same order.</param>
/// <param name="StartNormal">The outward unit normal to the start face.</param>
/// <param name="EndNormal">The outward unit normal to the end face.</param>
public readonly record struct ModelFittedRectangularMemberGeometry(ModelVector3D Axis,
    IReadOnlyList<ModelVector3D> StartContour, IReadOnlyList<ModelVector3D> EndContour,
    ModelVector3D StartNormal, ModelVector3D EndNormal);
