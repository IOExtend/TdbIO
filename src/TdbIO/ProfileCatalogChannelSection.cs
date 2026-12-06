namespace TdbIO;

/// <summary>A fixed channel with sharp-tipped flanges in millimetres.</summary>
/// <param name="Height">The overall depth of the channel.</param>
/// <param name="Width">The overall width of a flange.</param>
/// <param name="WebThickness">The thickness of the web.</param>
/// <param name="FlangeThickness">The thickness of each flange measured at half the section width.</param>
/// <param name="RootRadius">The radius joining each flange to the inner web.</param>
public readonly record struct ProfileCatalogChannelSection(
    double Height, double Width, double WebThickness, double FlangeThickness, double RootRadius)
{
    /// <summary>The rise of the inner flange face per unit of width towards the tip. Zero for parallel flanges.</summary>
    public double FlangeSlope { get; internal init; }

    /// <summary>The height of the upper inner face at the flange tip, measured from mid-height.</summary>
    public double InnerFlangeTipHeight => Height / 2 - FlangeThickness + Width / 2 * FlangeSlope;

    /// <summary>The height of the upper fillet's tangent point on the inner web, measured from mid-height.</summary>
    public double InnerWebTangentHeight => Height / 2 - FlangeThickness +
        (WebThickness + RootRadius - Width / 2) * FlangeSlope - RootRadius * double.Hypot(1, FlangeSlope);

    /// <summary>The angle between the fillet's web and flange tangent points, in radians.</summary>
    public double RootFilletSweepRadians => Math.PI / 2 - Math.Atan(FlangeSlope);
}
