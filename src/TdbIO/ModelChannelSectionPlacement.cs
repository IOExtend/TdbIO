namespace TdbIO;

/// <summary>The supported positioning of a straight channel with the outside of its web at the reference line.</summary>
/// <param name="HeightFactor">The center shift along local Y as a fraction of the overall section height.</param>
public readonly record struct ModelChannelSectionPlacement(double HeightFactor);
