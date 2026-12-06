namespace TdbIO;

/// <summary>The stock of a straight PCTRI footing in model millimetres.</summary>
public sealed class ModelFlaredFootingGeometry
{
    internal ModelFlaredFootingGeometry(ModelVector3D axis, ModelVector3D[] startContour, ModelVector3D[] endContour)
    {
        Axis = axis;
        StartContour = Array.AsReadOnly(startContour);
        EndContour = Array.AsReadOnly(endContour);
    }

    /// <summary>The unit direction from the first end face to the last.</summary>
    public ModelVector3D Axis { get; }

    /// <summary>The six vertices of the first end face in boundary order.</summary>
    public IReadOnlyList<ModelVector3D> StartContour { get; }

    /// <summary>The six vertices of the last end face in the same order.</summary>
    public IReadOnlyList<ModelVector3D> EndContour { get; }
}
