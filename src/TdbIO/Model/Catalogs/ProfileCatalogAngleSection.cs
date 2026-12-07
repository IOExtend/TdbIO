namespace TdbIO;

/// <summary>A fixed equal-thickness angle with corner radii in millimetres.</summary>
/// <param name="Section">The dimensions of the two legs.</param>
/// <param name="RootRadius">The inside radius between the legs.</param>
/// <param name="ToeRadius">The radius at the inside edge of each leg tip.</param>
public readonly record struct ProfileCatalogAngleSection(ModelAngleSection Section, double RootRadius, double ToeRadius);
