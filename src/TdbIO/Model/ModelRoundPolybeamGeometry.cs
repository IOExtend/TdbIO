namespace TdbIO;

/// <summary>The analytic stock geometry of a supported round polybeam in model millimetres.</summary>
/// <param name="Section">The circular section swept along the reference path.</param>
/// <param name="Arc">The circular portion of the centerline.</param>
/// <param name="ArcStart">The first point of the circular portion.</param>
/// <param name="ArcEnd">The last point of the circular portion.</param>
/// <param name="LegStart">The start of the incoming straight leg, or null for an arc with no incoming leg.</param>
/// <param name="LegEnd">The end of the outgoing straight leg, or null for an arc with no outgoing leg.</param>
public readonly record struct ModelRoundPolybeamGeometry(ModelRoundSection Section, ModelPolybeamArc Arc,
    ModelVector3D ArcStart, ModelVector3D ArcEnd, ModelVector3D? LegStart, ModelVector3D? LegEnd);

/// <summary>A filled round sweep used as a cutting tool, with its resolved trimming planes.</summary>
/// <param name="Sweep">The outer sweep of the stored path in model millimetres.</param>
/// <param name="TrimmingPlanes">The operand plane cuts in stored order. Each plane retains its negative half-space.</param>
public readonly record struct ModelRoundPolybeamCutGeometry(ModelRoundPolybeamGeometry Sweep,
    IReadOnlyList<ModelCutBoundaryPlane> TrimmingPlanes);
