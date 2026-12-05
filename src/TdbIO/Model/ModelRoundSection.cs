namespace TdbIO;

/// <summary>A circular profile section in millimetres.</summary>
/// <param name="OuterDiameter">The outside diameter.</param>
/// <param name="InnerDiameter">The inside diameter, or zero for a solid round section.</param>
public readonly record struct ModelRoundSection(double OuterDiameter, double InnerDiameter);
