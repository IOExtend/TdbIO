namespace TdbIO.Scene;

/// <summary>What the conversion did with the geometry of one part.</summary>
public enum TdbGeometryDiagnosticKind
{
    /// <summary>The part's proxy box uses the default dimensions because none were read from the profile name.</summary>
    FallbackDimensions,

    /// <summary>The part has no usable geometry (no endpoints or a degenerate axis) and got no mesh.</summary>
    NoGeometry,
}

/// <summary>One finding about proxy box dimensions or missing geometry for a part in the scene.</summary>
/// <param name="Kind">The kind of the finding.</param>
/// <param name="ElementId">The id of the scene element of the part.</param>
/// <param name="SourceId">The source identifier of the part: its GUID, or <c>part:{id}</c> when the GUID is empty.</param>
/// <param name="Profile">The profile name of the part, or an empty string.</param>
/// <param name="Message">The human-readable finding, ready to be written as a warning line. It names the part by
/// <paramref name="SourceId"/> and holds no text from the file.</param>
public sealed record TdbGeometryDiagnostic(
    TdbGeometryDiagnosticKind Kind,
    long ElementId,
    string SourceId,
    string Profile,
    string Message);
