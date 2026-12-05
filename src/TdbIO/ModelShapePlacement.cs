namespace TdbIO;

/// <summary>The placement of a catalog shape in model space.</summary>
/// <param name="Origin">The shape origin in model millimetres.</param>
/// <param name="AxisX">The unit direction of shape X in the model.</param>
/// <param name="AxisY">The unit direction of shape Y in the model.</param>
/// <param name="AxisZ">The unit direction of shape Z in the model.</param>
public readonly record struct ModelShapePlacement(ModelVector3D Origin,
    ModelVector3D AxisX, ModelVector3D AxisY, ModelVector3D AxisZ)
{
    /// <summary>Transforms a point in shape millimetres to model millimetres.</summary>
    public ModelVector3D ToModelPoint(ModelVector3D point)
    {
        var offset = ToModelDirection(point);
        return new(Origin.X + offset.X, Origin.Y + offset.Y, Origin.Z + offset.Z);
    }

    /// <summary>Rotates a shape vector into the model without applying the origin.</summary>
    public ModelVector3D ToModelDirection(ModelVector3D direction) => new(
        AxisX.X * direction.X + AxisY.X * direction.Y + AxisZ.X * direction.Z,
        AxisX.Y * direction.X + AxisY.Y * direction.Y + AxisZ.Y * direction.Z,
        AxisX.Z * direction.X + AxisY.Z * direction.Y + AxisZ.Z * direction.Z);
}
