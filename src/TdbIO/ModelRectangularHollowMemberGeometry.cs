namespace TdbIO;

/// <summary>The placed geometry of a supported straight rectangular tube in model millimetres.</summary>
/// <param name="Section">The resolved catalog section.</param>
/// <param name="StartCenter">The center of the start section.</param>
/// <param name="EndCenter">The center of the end section.</param>
/// <param name="Axis">The unit direction from start to end.</param>
/// <param name="HeightAxis">The unit direction along the height of the section.</param>
/// <param name="WidthAxis">The unit direction along the width of the section.</param>
public readonly record struct ModelRectangularHollowMemberGeometry(ProfileCatalogRectangularHollowSection Section,
    ModelVector3D StartCenter, ModelVector3D EndCenter, ModelVector3D Axis,
    ModelVector3D HeightAxis, ModelVector3D WidthAxis);
