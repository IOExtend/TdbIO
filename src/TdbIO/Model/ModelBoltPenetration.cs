namespace TdbIO;

/// <summary>Two consecutive hole records describing a bolt penetration through one part.</summary>
/// <param name="First">The first boundary in stored hole-number order.</param>
/// <param name="Second">The second boundary in stored hole-number order.</param>
public readonly record struct ModelBoltPenetration(ModelBoltHole First, ModelBoltHole Second)
{
    /// <summary>The positive distance between the two stored offsets along the bolt axis.</summary>
    public double Length => First.PointZ - Second.PointZ;

    /// <summary>The first boundary in the bolt group's local coordinates, when the reference axis is resolved.</summary>
    public ModelVector3D? FirstLocalPoint { get; internal init; }

    /// <summary>The second boundary in the bolt group's local coordinates, when the reference axis is resolved.</summary>
    public ModelVector3D? SecondLocalPoint { get; internal init; }

    internal double? ExtendedExitZ { get; init; }
}

/// <summary>The segment of an individual bolt axis through a base plate, in model millimetres.</summary>
/// <param name="PatternPointIndex">The zero-based index in the stored bolt point list.</param>
/// <param name="Part">The plate part confirmed by the stored reference penetration.</param>
/// <param name="First">The intersection with the larger local Z coordinate.</param>
/// <param name="Second">The intersection with the smaller local Z coordinate.</param>
public readonly record struct ModelBoltPlatePassage(
    int PatternPointIndex, ModelPart Part, ModelVector3D First, ModelVector3D Second);

/// <summary>The segment of an individual bolt axis through a supported part's base geometry in model millimetres.</summary>
/// <param name="PatternPointIndex">The zero-based index in the stored bolt point list.</param>
/// <param name="Part">The linked part confirmed by the stored reference penetration.</param>
/// <param name="First">The intersection with the larger local Z coordinate.</param>
/// <param name="Second">The intersection with the smaller local Z coordinate.</param>
public readonly record struct ModelBoltBasePassage(
    int PatternPointIndex, ModelPart Part, ModelVector3D First, ModelVector3D Second);

/// <summary>The two stored intermediate coordinates and count from a table 142 row.</summary>
/// <param name="First">The first stored intermediate point.</param>
/// <param name="Second">The second stored intermediate point.</param>
/// <param name="HoleRecordCount">The stored number of table 140 boundary rows.</param>
public readonly record struct ModelBoltHoleSpan(ModelPoint First, ModelPoint Second, int HoleRecordCount)
{
    /// <summary>The distance between the stored intermediate points.</summary>
    public double Length => double.Hypot(double.Hypot(First.X - Second.X, First.Y - Second.Y), First.Z - Second.Z);
}
