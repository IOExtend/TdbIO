namespace TdbIO;

/// <summary>A point in the profile catalogue's cross-section plane, in millimetres.</summary>
public readonly record struct ProfileCatalogPoint(double X, double Y);

/// <summary>A circular opening in a catalogue cross section, in millimetres.</summary>
public readonly record struct ProfileCatalogCircle(ProfileCatalogPoint Center, double Radius);

/// <summary>A supported fixed catalogue cross section with a straight outer boundary and circular openings.</summary>
public sealed class ProfileCatalogOutline
{
    internal ProfileCatalogOutline(ProfileCatalogDimensions dimensions, ProfileCatalogPoint[] boundary,
        ProfileCatalogCircle[] holes)
    {
        Dimensions = dimensions;
        Boundary = Array.AsReadOnly(boundary);
        Holes = Array.AsReadOnly(holes);
    }

    /// <summary>The catalogue height and width, in millimetres.</summary>
    public ProfileCatalogDimensions Dimensions { get; }

    /// <summary>The outer boundary in stored order, without a repeated closing point.</summary>
    public IReadOnlyList<ProfileCatalogPoint> Boundary { get; }

    /// <summary>The circular holes in stored loop order.</summary>
    public IReadOnlyList<ProfileCatalogCircle> Holes { get; }
}
