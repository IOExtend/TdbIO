namespace TdbIO;

/// <summary>The reference path of a supported polybeam or polybeam cut operand in model coordinates.</summary>
public sealed class ModelPolybeamPath
{
    internal ModelPolybeamPath(ModelVector3D[] vertices, ModelPolybeamArc arc)
    {
        Vertices = Array.AsReadOnly(vertices);
        Arc = arc;
    }

    /// <summary>The ordered endpoints of the straight and circular edges, in millimetres.</summary>
    public IReadOnlyList<ModelVector3D> Vertices { get; }

    /// <summary>The circular edge. Other consecutive pairs of vertices form straight edges.</summary>
    public ModelPolybeamArc Arc { get; }
}

/// <summary>A circular edge in a polybeam reference path.</summary>
/// <param name="StartVertexIndex">The index of the first endpoint. The arc ends at the next vertex.</param>
/// <param name="Center">The circle center in model coordinates, in millimetres.</param>
/// <param name="Normal">The unit axis of positive rotation from the first endpoint.</param>
/// <param name="Radius">The circle radius in millimetres.</param>
/// <param name="SweepRadians">The angle from the first endpoint to the second around the normal.</param>
public readonly record struct ModelPolybeamArc(int StartVertexIndex, ModelVector3D Center, ModelVector3D Normal,
    double Radius, double SweepRadians);
