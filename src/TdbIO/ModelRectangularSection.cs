namespace TdbIO;

/// <summary>A solid rectangular section in millimetres.</summary>
/// <param name="Height">The dimension along local Y.</param>
/// <param name="Width">The dimension along local Z.</param>
public readonly record struct ModelRectangularSection(double Height, double Width);
