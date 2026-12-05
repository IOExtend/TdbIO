using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>The saved object-group display overrides in a Tekla object representation (.rep) file.</summary>
public sealed class ObjectRepresentationDocument : TdbDocument
{
    private ObjectRepresentationDocument(string encodingName, string version, IReadOnlyList<ObjectRepresentationRule> rules)
        : base(TdbFileKind.ObjectRepresentation, [])
    {
        EncodingName = encodingName;
        Version = version;
        Rules = rules;
    }

    /// <summary>The encoding used to decode the file.</summary>
    public string EncodingName { get; }

    /// <summary>The saved format version.</summary>
    public string Version { get; }

    /// <summary>The rules in file order. Earlier rules take precedence for settings they specify.</summary>
    public IReadOnlyList<ObjectRepresentationRule> Rules { get; }

    internal static ObjectRepresentationDocument Create(byte[] data, Encoding? encoding)
    {
        string text = TextDecoding.Decode(data, encoding, out string encodingName);
        var (version, rules) = ObjectRepresentationReader.Read(text);
        return new(encodingName, version, rules);
    }
}

/// <summary>A Tekla object representation row.</summary>
/// <param name="GroupName">The stored group name with Tekla's space separators decoded.</param>
/// <param name="ColorCode">The stored color code. The standard color-by-class code is -2.</param>
/// <param name="VisibilityCode">The stored visibility code. The standard visible code is 10.</param>
/// <param name="AttributeName">The saved color-by-attribute setting, or null when unset.</param>
/// <param name="Rgb">The explicit custom color, if present.</param>
/// <param name="UtilityLimits">The four stored analysis utility thresholds, in file order.</param>
public sealed record ObjectRepresentationRule(string GroupName, int ColorCode, int VisibilityCode,
    string? AttributeName, ObjectRepresentationRgb? Rgb, IReadOnlyList<double> UtilityLimits);

/// <summary>A custom object representation color with 8-bit RGB channels.</summary>
/// <param name="Red">The red channel.</param>
/// <param name="Green">The green channel.</param>
/// <param name="Blue">The blue channel.</param>
public readonly record struct ObjectRepresentationRgb(byte Red, byte Green, byte Blue);
