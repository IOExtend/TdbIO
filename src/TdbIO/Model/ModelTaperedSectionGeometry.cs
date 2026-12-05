namespace TdbIO;

/// <summary>The placed base contours of a straight tapered section, in model millimetres.</summary>
/// <param name="StartReference">The first point of the stored reference axis.</param>
/// <param name="EndReference">The last point of the stored reference axis.</param>
/// <param name="Axis">The unit direction from start to end.</param>
/// <param name="StartContour">The start section in boundary order.</param>
/// <param name="EndContour">The end section in the same boundary order, with corresponding vertices.</param>
public readonly record struct ModelTaperedSectionGeometry(ModelVector3D StartReference, ModelVector3D EndReference,
    ModelVector3D Axis, IReadOnlyList<ModelVector3D> StartContour, IReadOnlyList<ModelVector3D> EndContour)
{
    /// <summary>Resolves the planes of a four-sided tapered tool in model millimetres.</summary>
    /// <param name="contactPlane">An optional outward plane to which the end contour may be aligned
    /// along the tool axis, within 0.0001 mm per vertex.</param>
    /// <returns>The corresponding planes and end contour, or null when the section or contact is unsupported.</returns>
    public ModelTaperedCutPrismGeometry? ResolveRectangularCutPrismGeometry(ModelCutBoundaryPlane? contactPlane = null) =>
        Internal.CutPrismReader.Read(this, contactPlane);
}
