namespace TdbIO;

/// <summary>A solid rectangular section in millimetres.</summary>
/// <param name="Height">The dimension along local Y on straight parts or model Z on horizontal arcs.</param>
/// <param name="Width">The dimension along local Z on straight parts or the radial direction on horizontal arcs.</param>
public readonly record struct ModelRectangularSection(double Height, double Width);
