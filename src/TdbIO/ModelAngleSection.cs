namespace TdbIO;

/// <summary>The dimensions of an equal-thickness angle section in millimetres.</summary>
/// <param name="Height">The overall leg length along local Y.</param>
/// <param name="Width">The overall leg length along local Z.</param>
/// <param name="Thickness">The common thickness of both legs.</param>
public readonly record struct ModelAngleSection(double Height, double Width, double Thickness);
