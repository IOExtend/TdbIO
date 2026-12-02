namespace TdbIO;

/// <summary>The two face boundaries of a straight-edged base plate in model coordinates, relative to its stored midplane.</summary>
public sealed class ModelPlateGeometry
{
    internal ModelPlateGeometry(double thickness, ModelVector3D normal, ModelVector3D[] negativeFace, ModelVector3D[] positiveFace)
    {
        Thickness = thickness;
        Normal = normal;
        NegativeFace = Array.AsReadOnly(negativeFace);
        PositiveFace = Array.AsReadOnly(positiveFace);
    }

    /// <summary>The thickness from the stored plate profile, in millimetres.</summary>
    public double Thickness { get; }

    /// <summary>The unit normal pointing from <see cref="NegativeFace"/> to <see cref="PositiveFace"/>.</summary>
    public ModelVector3D Normal { get; }

    /// <summary>The model-space contour at minus half the thickness, in stored point order.</summary>
    public IReadOnlyList<ModelVector3D> NegativeFace { get; }

    /// <summary>The model-space contour at plus half the thickness, in stored point order.</summary>
    public IReadOnlyList<ModelVector3D> PositiveFace { get; }
}
