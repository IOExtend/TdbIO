namespace TdbIO;

/// <summary>A tapered I-section with equal flange sizes and a lower flange parallel to the reference axis.</summary>
/// <param name="StartHeight">The vertical height at the start, in millimetres.</param>
/// <param name="EndHeight">The vertical height at the end, in millimetres.</param>
/// <param name="WebThickness">The web thickness, in millimetres.</param>
/// <param name="FlangeThickness">The thickness of each flange, perpendicular to its face, in millimetres.</param>
/// <param name="FlangeWidth">The width of each flange, in millimetres.</param>
/// <param name="LowerFlangeOffset">The local Y offset from the reference axis to the lower flange underside, in millimetres.</param>
public readonly record struct ModelTaperedISection(
    double StartHeight, double EndHeight, double WebThickness, double FlangeThickness,
    double FlangeWidth, double LowerFlangeOffset);
