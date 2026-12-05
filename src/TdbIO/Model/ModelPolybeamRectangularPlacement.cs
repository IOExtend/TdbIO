namespace TdbIO;

/// <summary>The center offsets of a supported rectangular section on a horizontal polybeam arc.</summary>
/// <param name="HeightOffset">The offset along model Z from the reference arc, in millimetres.</param>
/// <param name="RadialOffset">The offset away from the arc center, in millimetres.</param>
public readonly record struct ModelPolybeamRectangularPlacement(double HeightOffset, double RadialOffset);
