namespace TdbIO;

/// <summary>A fixed channel with parallel, sharp-tipped flanges in millimetres.</summary>
/// <param name="Height">The overall depth of the channel.</param>
/// <param name="Width">The overall width of a flange.</param>
/// <param name="WebThickness">The thickness of the web.</param>
/// <param name="FlangeThickness">The thickness of each flange.</param>
/// <param name="RootRadius">The radius joining each flange to the inner web.</param>
public readonly record struct ProfileCatalogChannelSection(
    double Height, double Width, double WebThickness, double FlangeThickness, double RootRadius);
