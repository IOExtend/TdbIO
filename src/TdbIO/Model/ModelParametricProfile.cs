using System.Diagnostics.CodeAnalysis;

namespace TdbIO;

/// <summary>A parametric profile family whose cross section is built from the profile name.</summary>
public enum ModelParametricProfileFamily
{
    /// <summary>A welded I section, prefix <c>HI</c>: <c>HIh-s-t*b</c> or <c>HIh-s-t1*b1-t2*b2</c>.</summary>
    WeldedI = 1,

    /// <summary>A T section, prefix <c>T</c>: <c>Th-s-t-b</c>.</summary>
    T = 2,

    /// <summary>A Z section with one thickness, prefix <c>Z</c>: <c>Zh*b*t</c>.</summary>
    Z = 3,

    /// <summary>A C section with one thickness, prefix <c>C</c>: <c>Ch*b*t</c>.</summary>
    C = 4,
}

/// <summary>A supported parametric profile name and the cross section built from its dimensions.</summary>
/// <remarks>
/// The outline is centred on the section envelope. Positive Y points from the bottom to the top of the section and
/// positive X points to the side toward which the C flanges open. All values are in millimetres.
/// </remarks>
public sealed class ModelParametricProfile
{
    internal ModelParametricProfile(ModelParametricProfileFamily family, string prefix, double[] values,
        ProfileCatalogOutline outline)
    {
        Family = family;
        Prefix = prefix;
        Values = Array.AsReadOnly(values);
        Outline = outline;
    }

    /// <summary>The profile family.</summary>
    public ModelParametricProfileFamily Family { get; }

    /// <summary>The name prefix, such as <c>HI</c>.</summary>
    public string Prefix { get; }

    /// <summary>The dimensions in the order of the name, in millimetres.</summary>
    public IReadOnlyList<double> Values { get; }

    /// <summary>The envelope height along section Y and width along section X.</summary>
    public ProfileCatalogDimensions Dimensions => Outline.Dimensions;

    /// <summary>The polygonal cross section, centred on its envelope, without holes.</summary>
    public ProfileCatalogOutline Outline { get; }

    /// <summary>Parses a full profile name such as <c>HI400-15-20*300</c> or <c>C200*60*3</c>.</summary>
    /// <param name="profileName">The prefix followed by the dimensions. Whitespace between them is ignored.</param>
    /// <param name="profile">The parsed profile, or null when the name is not a supported parametric form.</param>
    /// <returns>True when the name has a supported prefix and the dimensions give a valid section.</returns>
    public static bool TryParse(string? profileName, [NotNullWhen(true)] out ModelParametricProfile? profile)
    {
        profile = null;
        if (string.IsNullOrEmpty(profileName))
            return false;

        int end = 0;
        while (end < profileName.Length && char.IsAsciiLetterUpper(profileName[end])) end++;
        profile = Internal.ParametricProfileReader.Read(profileName[..end], profileName.AsSpan(end));
        return profile is not null;
    }
}
