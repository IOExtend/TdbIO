namespace TdbIO;

/// <summary>The placed geometry of a supported straight channel in model millimetres.</summary>
/// <param name="Section">The resolved catalog section.</param>
/// <param name="StartWebCenter">The midpoint on the outside web face at the start.</param>
/// <param name="EndWebCenter">The midpoint on the outside web face at the end.</param>
/// <param name="Axis">The unit direction from start to end.</param>
/// <param name="HeightAxis">The unit direction along the height of the section.</param>
/// <param name="WidthAxis">The unit direction from the web toward the flange tips.</param>
public readonly record struct ModelChannelMemberGeometry(ProfileCatalogChannelSection Section,
    ModelVector3D StartWebCenter, ModelVector3D EndWebCenter, ModelVector3D Axis,
    ModelVector3D HeightAxis, ModelVector3D WidthAxis);
