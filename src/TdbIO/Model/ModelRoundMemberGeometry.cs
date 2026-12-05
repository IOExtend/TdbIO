namespace TdbIO;

/// <summary>The positioned circular section of a supported straight member in model millimetres.</summary>
/// <param name="Section">The outer and inner diameters in millimetres.</param>
/// <param name="StartCenter">The center of the positioned start face.</param>
/// <param name="EndCenter">The center of the positioned end face.</param>
/// <param name="Axis">The unit direction from start to end.</param>
/// <param name="HeightAxis">The unit section height direction.</param>
/// <param name="WidthAxis">The unit section width direction.</param>
public readonly record struct ModelRoundMemberGeometry(ModelRoundSection Section,
    ModelVector3D StartCenter, ModelVector3D EndCenter, ModelVector3D Axis,
    ModelVector3D HeightAxis, ModelVector3D WidthAxis);
