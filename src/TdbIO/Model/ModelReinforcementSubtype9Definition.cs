namespace TdbIO;

/// <summary>The stored attributes and point-list references of a subtype-9 reinforcement definition.</summary>
/// <param name="Attributes">The resolved table 114 row, when available.</param>
/// <param name="Elements8">The table 115 elements reached from byte 8 of the table 113 row, in link order.</param>
/// <param name="Elements12">The table 117 elements reached from byte 12 of the table 113 row, in link order.</param>
public sealed record ModelReinforcementSubtype9Definition(
    ReinforcementSubtype9Attributes? Attributes,
    IReadOnlyList<ReinforcementSubtype9Element> Elements8,
    IReadOnlyList<ReinforcementSubtype9Element> Elements12)
{
    /// <summary>The object's coordinate system from tables 3 and 47, when both rows are resolved.</summary>
    public ModelReinforcementFrame? StoredFrame { get; internal init; }

    /// <summary>Intersects the stored table 115 contours with a plane perpendicular to a single straight table 117 guide.</summary>
    /// <param name="fraction">The position from zero at the first guide point to one at the last.</param>
    /// <returns>Segments in the stored coordinate frame and contour order, or null for unsupported geometry.
    /// An empty result means the plane meets no contour in a segment.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fraction"/> is outside the range zero to one.</exception>
    public IReadOnlyList<ReinforcementContourSectionSegment>? ResolveContourSection(double fraction) =>
        Internal.ReinforcementContourSectionReader.Read(this, fraction);
}

/// <summary>The section of one stored table 115 contour, in that contour's coordinate frame.</summary>
/// <param name="ElementId">The table 115 element identifier.</param>
/// <param name="First">The first endpoint in boundary order.</param>
/// <param name="Second">The second endpoint in boundary order.</param>
public readonly record struct ReinforcementContourSectionSegment(int ElementId, ModelVector3D First, ModelVector3D Second);

/// <summary>The resolved text values and bend radius of a table 114 row.</summary>
/// <param name="Id">The attribute row identifier.</param>
/// <param name="Text8">The string referenced at byte 8, when resolved.</param>
/// <param name="Text12">The string referenced at byte 12, when resolved.</param>
/// <param name="Text16">The string referenced at byte 16, when resolved.</param>
/// <param name="Text20">The string referenced at byte 20, when resolved.</param>
/// <param name="Field24">The raw double-precision value stored at byte 24.</param>
public readonly record struct ReinforcementSubtype9Attributes(
    int Id, string? Text8, string? Text12, string? Text16, string? Text20, double Field24)
{
    /// <summary>The default Tekla class stored at byte 4.</summary>
    public int Class { get; init; }

    /// <summary>The name stored at byte 8, when resolved.</summary>
    public string? Name => Text8;

    /// <summary>The reinforcing steel grade stored at byte 12, when resolved.</summary>
    public string? Grade => Text12;

    /// <summary>The size label stored at byte 16, when resolved.</summary>
    public string? Size => Text16;

    /// <summary>The stored inner bend radius in millimetres.</summary>
    public double BendingRadius => Field24;
}

/// <summary>One element of a stored subtype-9 reinforcement definition.</summary>
/// <param name="Id">The element identifier in table 115 or 117.</param>
/// <param name="PointListId">The referenced table 36 point-list identifier.</param>
/// <param name="Points">The points in stored order and in their stored coordinate frame, when resolved.</param>
public readonly record struct ReinforcementSubtype9Element(int Id, int PointListId, IReadOnlyList<GeometryListPoint>? Points)
{
    internal ReinforcementLegFacePlacement? LegFacePlacement { get; init; }

    /// <summary>The resolved table 150 link and its inputs, when present on a table 117 element.</summary>
    public ReinforcementSubtype9Settings? StoredSettings { get; internal init; }
}

internal readonly record struct ReinforcementLegFacePlacement(int Layer, double Offset, bool Reversed);

/// <summary>Stored settings and scalar inputs referenced by a table 117 element through table 150.</summary>
/// <param name="Id">The table 150 row identifier.</param>
/// <param name="SettingsId">The stored table 51 settings identifier.</param>
/// <param name="ValueListId">The first table 52 block identifier, or zero when absent.</param>
/// <param name="Field20">The raw integer at byte 20 of the table 51 row, when resolved.</param>
/// <param name="Field24">The raw integer at byte 24 of the table 51 row, when resolved.</param>
/// <param name="Values">The stored scalars across all table 52 blocks, in link order.</param>
public sealed record ReinforcementSubtype9Settings(int Id, int SettingsId, int ValueListId, int? Field20,
    int? Field24, IReadOnlyList<double> Values)
{
    /// <summary>The requested bar count for a supported count-based guideline, when stored.</summary>
    public int? RequestedBarCount { get; internal init; }
}

/// <summary>Bar leg and endpoint offsets stored for a RebarSet, in millimetres.</summary>
/// <param name="AtDepth">The leg depth offset excluding bar radius, or null when unset.</param>
/// <param name="Start">The offset at the start of the bar, or null when unset.</param>
/// <param name="End">The offset at the end of the bar, or null when unset.</param>
public readonly record struct ReinforcementBarOffsets(double? AtDepth, double? Start, double? End);

/// <summary>The object associations stored for a subtype-9 reinforcement in table 145.</summary>
/// <param name="RelatedSetIds">The related subtype-9 reinforcement identifiers reached from byte 4, in link order.</param>
/// <param name="PartIds">The part identifiers reached from byte 8, in link order.</param>
public sealed record ReinforcementSubtype9Associations(IReadOnlyList<int> RelatedSetIds, IReadOnlyList<int> PartIds);
