namespace TdbIO;

/// <summary>A fixed rectangular hollow section in millimetres.</summary>
/// <param name="Height">The outside height.</param>
/// <param name="Width">The outside width.</param>
/// <param name="WallThickness">The wall thickness.</param>
/// <param name="OuterCornerRadius">The outside corner radius.</param>
public readonly record struct ProfileCatalogRectangularHollowSection(
    double Height, double Width, double WallThickness, double OuterCornerRadius)
{
    /// <summary>The inside corner radius, or zero for a sharp inside corner.</summary>
    public double InnerCornerRadius => Math.Max(0, OuterCornerRadius - WallThickness);
}
