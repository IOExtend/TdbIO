namespace TdbIO;

/// <summary>Rectangular dimensions at the ends of a supported tapered PRMD profile.</summary>
/// <param name="Start">The height and width at the stored start point, in millimetres.</param>
/// <param name="End">The height and width at the stored end point, in millimetres.</param>
public readonly record struct ModelTaperedRectangularSection(ModelRectangularSection Start, ModelRectangularSection End);
