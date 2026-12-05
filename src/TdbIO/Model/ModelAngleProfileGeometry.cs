namespace TdbIO;

/// <summary>A positioned angle with resolved root and toe geometry.</summary>
/// <param name="Member">The nominal section and its placed outside-corner line.</param>
/// <param name="RootRadius">The inside radius between the legs, in millimetres.</param>
/// <param name="ToeRadius">The radius at the inside edge of each leg tip, in millimetres.</param>
/// <param name="UsesCatalog">Whether the supplied profile catalog provided the radii.</param>
public readonly record struct ModelAngleProfileGeometry(ModelAngleMemberGeometry Member,
    double RootRadius, double ToeRadius, bool UsesCatalog)
{
    /// <summary>The quarter arc at the inside edge of the height leg tip.</summary>
    public ModelAngleBoundaryArc HeightToe => new(Member.Section.Thickness - ToeRadius,
        Member.Section.Height - ToeRadius, ToeRadius, 0, 1, -1);

    /// <summary>The quarter arc at the inside corner between the legs.</summary>
    public ModelAngleBoundaryArc Root => new(Member.Section.Thickness + RootRadius,
        Member.Section.Thickness + RootRadius, RootRadius, -1, 0, 1);

    /// <summary>The quarter arc at the inside edge of the width leg tip.</summary>
    public ModelAngleBoundaryArc WidthToe => new(Member.Section.Width - ToeRadius,
        Member.Section.Thickness - ToeRadius, ToeRadius, 0, 1, -1);
}

/// <summary>A circular corner in coordinates measured from the outside corner along the two legs.</summary>
/// <param name="CenterWidth">Distance along the width leg to the circle center, in millimetres.</param>
/// <param name="CenterHeight">Distance along the height leg to the circle center, in millimetres.</param>
/// <param name="Radius">The radius in millimetres. Zero represents a square corner.</param>
/// <param name="StartWidthDirection">Width component of the unit radius at the start of the arc.</param>
/// <param name="StartHeightDirection">Height component of the unit radius at the start of the arc.</param>
/// <param name="QuarterTurn">Signed number of quarter turns in the width-height plane.</param>
public readonly record struct ModelAngleBoundaryArc(double CenterWidth, double CenterHeight, double Radius,
    int StartWidthDirection, int StartHeightDirection, int QuarterTurn);
