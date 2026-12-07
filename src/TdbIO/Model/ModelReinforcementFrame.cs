namespace TdbIO;

/// <summary>A reinforcement object's stored local coordinate system in model millimetres.</summary>
/// <param name="Origin">The model coordinates of the origin.</param>
/// <param name="AxisX">The normalized first stored direction.</param>
/// <param name="AxisY">The normalized second stored direction.</param>
/// <param name="AxisZ">The normalized cross product of the first and second directions.</param>
public readonly record struct ModelReinforcementFrame(
    ModelVector3D Origin, ModelVector3D AxisX, ModelVector3D AxisY, ModelVector3D AxisZ)
{
    /// <summary>Transforms a point expressed in this local system to model millimetres.</summary>
    public ModelVector3D ToModelPoint(ModelVector3D point) => new(
        Origin.X + point.X * AxisX.X + point.Y * AxisY.X + point.Z * AxisZ.X,
        Origin.Y + point.X * AxisX.Y + point.Y * AxisY.Y + point.Z * AxisZ.Y,
        Origin.Z + point.X * AxisX.Z + point.Y * AxisY.Z + point.Z * AxisZ.Z);

    internal ModelVector3D ToModelVector(ModelVector3D vector) => new(
        vector.X * AxisX.X + vector.Y * AxisY.X + vector.Z * AxisZ.X,
        vector.X * AxisX.Y + vector.Y * AxisY.Y + vector.Z * AxisZ.Y,
        vector.X * AxisX.Z + vector.Y * AxisY.Z + vector.Z * AxisZ.Z);
}
