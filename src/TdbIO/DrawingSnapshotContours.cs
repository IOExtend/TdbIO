namespace TdbIO;

/// <summary>A group of contours in a drawing snapshot.</summary>
/// <param name="Offset">The byte offset of the group command tag.</param>
/// <param name="Tag">The stored contour command tag.</param>
/// <param name="Contours">The individual contours in file order.</param>
/// <param name="Hatch">The hatch pattern that directly precedes the contour command, when present.</param>
public readonly record struct DrawingSnapshotContourGroup(long Offset, byte Tag,
    IReadOnlyList<DrawingSnapshotContour> Contours, DrawingSnapshotHatch? Hatch);

/// <summary>An ordered sequence of contour segments in view-relative paper millimetres.</summary>
/// <param name="Offset">The byte offset of the individual contour tag.</param>
/// <param name="Segments">The stored sequence of straight and circular segments.</param>
public readonly record struct DrawingSnapshotContour(long Offset, IReadOnlyList<DrawingSnapshotContourSegment> Segments);

/// <summary>A straight or circular segment of a stored contour.</summary>
/// <param name="Start">The first endpoint.</param>
/// <param name="End">The second endpoint.</param>
/// <param name="SagittaRatio">The stored signed sagitta ratio of a circular segment, or null for a straight segment.</param>
public readonly record struct DrawingSnapshotContourSegment(DrawingPoint2D Start, DrawingPoint2D End, float? SagittaRatio);

/// <summary>A stored hatch pattern applied to a snapshot contour.</summary>
/// <param name="Offset">The byte offset of the pattern header within the style record.</param>
/// <param name="RawHeader">The stored bytes of the pattern header before the first family.</param>
/// <param name="Families">The stored line families in pattern coordinates.</param>
public readonly record struct DrawingSnapshotHatch(long Offset, ReadOnlyMemory<byte> RawHeader,
    IReadOnlyList<DrawingSnapshotHatchFamily> Families)
{
    /// <summary>The first stored color code in the hatch header.</summary>
    public uint ColorCode { get; internal init; }

    /// <summary>The second stored color code in the hatch header.</summary>
    public uint SecondaryColorCode { get; internal init; }

    /// <summary>The stored placement of the hatch pattern.</summary>
    public DrawingSnapshotHatchPlacement Placement { get; internal init; }
}

/// <summary>The placement of a stored hatch pattern relative to its drawing view.</summary>
/// <param name="FirstScale">The first stored scale coefficient.</param>
/// <param name="SecondScale">The second stored scale coefficient.</param>
/// <param name="ScaleFactor">The stored common scale multiplier.</param>
/// <param name="StoredOrigin">The origin in the unscaled and unrotated frame.</param>
/// <param name="RotationDegrees">The stored rotation in degrees in the XY plane.</param>
public readonly record struct DrawingSnapshotHatchPlacement(double FirstScale, double SecondScale,
    double ScaleFactor, DrawingPoint2D StoredOrigin, double RotationDegrees)
{
    /// <summary>The combined scale when the two stored scale coefficients are equal.</summary>
    public double? UniformScale => FirstScale == SecondScale ? FirstScale * ScaleFactor : null;

    /// <summary>The hatch origin in view-relative paper millimetres for a uniform scale.</summary>
    public DrawingPoint2D? OriginInView => ToViewPoint(default);

    /// <summary>Projects a pattern point to view-relative paper millimetres for a uniform scale.</summary>
    /// <returns>The projected point, or null if the stored scale coefficients differ.</returns>
    public DrawingPoint2D? ToViewPoint(DrawingPoint2D point)
    {
        if (UniformScale is not double scale)
            return null;

        double x = (StoredOrigin.X + point.X) * scale;
        double y = (StoredOrigin.Y + point.Y) * scale;
        var (sin, cos) = Math.SinCos(RotationDegrees * (Math.PI / 180));
        return new DrawingPoint2D(x * cos - y * sin, x * sin + y * cos);
    }
}

/// <summary>A family of parallel lines in a snapshot hatch pattern.</summary>
/// <param name="AngleDegrees">The stored line angle in degrees.</param>
/// <param name="Offset">The displacement between successive lines, in the local axes of the line.</param>
/// <param name="Origin">The origin of the first line in pattern coordinates.</param>
/// <param name="Dashes">The stored dash lengths. Positive lengths specify strokes, negative lengths specify gaps,
/// and zero specifies a point.</param>
public readonly record struct DrawingSnapshotHatchFamily(double AngleDegrees, DrawingPoint2D Offset,
    DrawingPoint2D Origin, IReadOnlyList<double> Dashes);
