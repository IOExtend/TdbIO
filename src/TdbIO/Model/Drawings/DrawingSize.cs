namespace TdbIO;

/// <summary>The size of a drawing in its stored orientation.</summary>
/// <param name="Width">The width in millimetres.</param>
/// <param name="Height">The height in millimetres.</param>
public readonly record struct DrawingSize(double Width, double Height);
