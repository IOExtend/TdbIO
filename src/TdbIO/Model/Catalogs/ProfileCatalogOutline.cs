namespace TdbIO;

/// <summary>A point in the profile catalogue's cross-section plane, in millimetres.</summary>
public readonly record struct ProfileCatalogPoint(double X, double Y);

/// <summary>A circular opening in a catalogue cross section, in millimetres.</summary>
public readonly record struct ProfileCatalogCircle(ProfileCatalogPoint Center, double Radius);

/// <summary>A supported fixed catalogue cross section with a polygonal or circular outer boundary and circular openings.</summary>
/// <remarks><see cref="ModelParametricProfile.Outline"/> uses the same type for a cross section built from a parametric name.</remarks>
public sealed class ProfileCatalogOutline
{
    internal ProfileCatalogOutline(ProfileCatalogDimensions dimensions, ProfileCatalogPoint[] boundary,
        ProfileCatalogCircle[] holes, ProfileCatalogCircle? outerCircle)
    {
        Dimensions = dimensions;
        Boundary = Array.AsReadOnly(boundary);
        Holes = Array.AsReadOnly(holes);
        OuterCircle = outerCircle;
    }

    /// <summary>The section height and width in millimetres, from the stored dimensions or the outline extents.</summary>
    public ProfileCatalogDimensions Dimensions { get; }

    /// <summary>The outer boundary points in stored order, without a repeated closing point.</summary>
    public IReadOnlyList<ProfileCatalogPoint> Boundary { get; }

    /// <summary>The circular outer boundary, or null for a polygonal outline.</summary>
    public ProfileCatalogCircle? OuterCircle { get; }

    /// <summary>The circular holes in stored loop order.</summary>
    public IReadOnlyList<ProfileCatalogCircle> Holes { get; }
}
