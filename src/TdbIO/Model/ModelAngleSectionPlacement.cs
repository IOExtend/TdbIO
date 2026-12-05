namespace TdbIO;

/// <summary>The confirmed placement of a straight angle section. Offsets are in millimetres.</summary>
/// <param name="StartOffset">The signed shift of the start along local X from the stored start point.</param>
/// <param name="EndOffset">The signed shift of the end along local X from the stored end point.</param>
/// <param name="HeightOffset">The offset to the outside corner along local Y.</param>
/// <param name="WidthOffset">The offset to the outside corner along local Z.</param>
public readonly record struct ModelAngleSectionPlacement(
    double StartOffset, double EndOffset, double HeightOffset, double WidthOffset);
