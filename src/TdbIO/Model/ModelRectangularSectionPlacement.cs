namespace TdbIO;

/// <summary>The position of a supported straight rectangular section. Offsets are in millimetres.</summary>
/// <param name="StartOffset">The signed shift of the start face along local X from the stored start point.</param>
/// <param name="EndOffset">The signed shift of the end face along local X from the stored end point.</param>
/// <param name="HeightOffset">The shift of the section center along local Y.</param>
/// <param name="WidthOffset">The shift of the section center along local Z.</param>
public readonly record struct ModelRectangularSectionPlacement(
    double StartOffset, double EndOffset, double HeightOffset, double WidthOffset);
