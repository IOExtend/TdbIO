namespace TdbIO;

/// <summary>A supported solid round member with a narrower coaxial cylindrical extension.</summary>
/// <param name="OperandId">The identifier of the part record that supplies the extension.</param>
/// <param name="StartCenter">The center of the host start face in model millimetres.</param>
/// <param name="ShoulderCenter">The common center of the host end and extension start faces in model millimetres.</param>
/// <param name="EndCenter">The center of the extension end face in model millimetres.</param>
/// <param name="Axis">The unit direction along the member toward the extension.</param>
/// <param name="WidthAxis">The unit section width direction.</param>
/// <param name="HeightAxis">The unit section height direction.</param>
/// <param name="BodyRadius">The host radius in millimetres.</param>
/// <param name="TipRadius">The extension radius in millimetres.</param>
public readonly record struct ModelRoundExtension(int OperandId, ModelVector3D StartCenter,
    ModelVector3D ShoulderCenter, ModelVector3D EndCenter, ModelVector3D Axis,
    ModelVector3D WidthAxis, ModelVector3D HeightAxis, double BodyRadius, double TipRadius);
