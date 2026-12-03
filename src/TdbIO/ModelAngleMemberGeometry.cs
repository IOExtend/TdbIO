namespace TdbIO;

/// <summary>The positioned section of a supported straight angle member in model millimetres.</summary>
/// <param name="Section">The nominal leg dimensions.</param>
/// <param name="StartCorner">The outside corner of the positioned start section.</param>
/// <param name="EndCorner">The outside corner of the positioned end section.</param>
/// <param name="Axis">The unit direction from start to end.</param>
/// <param name="HeightAxis">The unit direction opposite the section's height leg.</param>
/// <param name="WidthAxis">The unit direction along the section's width leg.</param>
public readonly record struct ModelAngleMemberGeometry(ModelAngleSection Section,
    ModelVector3D StartCorner, ModelVector3D EndCorner, ModelVector3D Axis, ModelVector3D HeightAxis, ModelVector3D WidthAxis)
{
    /// <summary>The root radius for the confirmed square-toed parametric variant, or null when the profile needs a catalog.</summary>
    public double? ParametricRootRadius => Section is { Height: 135, Width: 85, Thickness: 10 } ? 15 : null;
}
