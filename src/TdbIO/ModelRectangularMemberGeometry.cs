namespace TdbIO;

/// <summary>The positioned base prism of a supported straight rectangular part in model millimetres.</summary>
/// <param name="Section">The size of the solid rectangular section.</param>
/// <param name="StartCenter">The center of the positioned start face.</param>
/// <param name="EndCenter">The center of the positioned end face.</param>
/// <param name="Axis">The unit direction from start to end.</param>
/// <param name="HeightAxis">The unit section height axis opposite to the stored placement height direction.</param>
/// <param name="WidthAxis">The unit section width axis along the stored placement width direction.</param>
public readonly record struct ModelRectangularMemberGeometry(ModelRectangularSection Section,
    ModelVector3D StartCenter, ModelVector3D EndCenter, ModelVector3D Axis, ModelVector3D HeightAxis, ModelVector3D WidthAxis);
