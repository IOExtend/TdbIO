namespace TdbIO;

/// <summary>A placed rectangular section swept along a horizontal circular path.</summary>
/// <param name="BottomCenter">The circle center at the lower face elevation, in model millimetres.</param>
/// <param name="ReferenceRadial">The unit direction from the center to the start of the reference path.</param>
/// <param name="Height">The vertical height in millimetres.</param>
/// <param name="InnerBoundary">The inner arc on the lower face.</param>
/// <param name="OuterBoundary">The outer arc on the lower face.</param>
/// <param name="HasEndFitting">Whether at least one stored vertical fitting was applied.</param>
public readonly record struct ModelRectangularPolybeamGeometry(ModelVector3D BottomCenter,
    ModelVector3D ReferenceRadial, double Height, ModelPolybeamBoundaryArc InnerBoundary,
    ModelPolybeamBoundaryArc OuterBoundary, bool HasEndFitting);

/// <summary>A circular boundary measured from the reference radial direction around positive model Z.</summary>
/// <param name="Radius">The radius in millimetres.</param>
/// <param name="StartAngleRadians">The angle of the first endpoint.</param>
/// <param name="EndAngleRadians">The angle of the last endpoint.</param>
public readonly record struct ModelPolybeamBoundaryArc(double Radius, double StartAngleRadians, double EndAngleRadians)
{
    /// <summary>The positive difference between the end and start angles.</summary>
    public double SweepRadians => EndAngleRadians - StartAngleRadians;
}
