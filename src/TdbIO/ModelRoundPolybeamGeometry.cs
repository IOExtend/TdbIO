namespace TdbIO;

/// <summary>The analytic stock geometry of a supported hollow round polybeam in model millimetres.</summary>
/// <param name="Section">The hollow circular section swept along the reference path.</param>
/// <param name="Arc">The circular portion of the centerline.</param>
/// <param name="ArcStart">The first point of the circular portion.</param>
/// <param name="ArcEnd">The last point of the circular portion.</param>
/// <param name="LegStart">The start of the incoming straight leg, or null for an arc with no incoming leg.</param>
/// <param name="LegEnd">The end of the outgoing straight leg, or null for an arc with no outgoing leg.</param>
public readonly record struct ModelRoundPolybeamGeometry(ModelRoundSection Section, ModelPolybeamArc Arc,
    ModelVector3D ArcStart, ModelVector3D ArcEnd, ModelVector3D? LegStart, ModelVector3D? LegEnd);
