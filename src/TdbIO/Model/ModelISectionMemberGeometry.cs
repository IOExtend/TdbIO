namespace TdbIO;

/// <summary>The positioned base geometry of a straight parallel-flange I-section in model millimetres.</summary>
/// <param name="Section">The exact section definition from the profile catalog.</param>
/// <param name="StartCenter">The center of the positioned start face.</param>
/// <param name="EndCenter">The center of the positioned end face.</param>
/// <param name="Axis">The unit direction from start to end.</param>
/// <param name="HeightAxis">The unit axis along the section's height.</param>
/// <param name="WidthAxis">The unit axis along the section's width.</param>
public readonly record struct ModelISectionMemberGeometry(ProfileCatalogISection Section,
    ModelVector3D StartCenter, ModelVector3D EndCenter, ModelVector3D Axis, ModelVector3D HeightAxis, ModelVector3D WidthAxis);
