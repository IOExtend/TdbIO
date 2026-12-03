namespace TdbIO;

/// <summary>A bolt group's resolved local coordinate system in model space.</summary>
/// <param name="Origin">The model-space origin after the stored shifts along the local axes.</param>
/// <param name="AxisX">The unit vector along the bolt group's local X axis.</param>
/// <param name="AxisY">The unit vector along the bolt group's local Y axis.</param>
/// <param name="AxisZ">The unit vector along the bolt group's local Z axis.</param>
public readonly record struct ModelBoltFrame(ModelVector3D Origin, ModelVector3D AxisX, ModelVector3D AxisY, ModelVector3D AxisZ)
{
    /// <summary>Transforms a stored local point to model millimetres.</summary>
    public ModelVector3D ToModelPoint(ModelVector3D point) => new(
        Origin.X + point.X * AxisX.X + point.Y * AxisY.X + point.Z * AxisZ.X,
        Origin.Y + point.X * AxisX.Y + point.Y * AxisY.Y + point.Z * AxisZ.Y,
        Origin.Z + point.X * AxisX.Z + point.Y * AxisY.Z + point.Z * AxisZ.Z);
}
