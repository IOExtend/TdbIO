namespace TdbIO;

/// <summary>A reconstructed reinforcing bar centerline in model coordinates.</summary>
public sealed class ModelReinforcementPath
{
    internal ModelReinforcementPath(ModelVector3D[] vertices, ModelReinforcementArc[] arcs)
    {
        Vertices = Array.AsReadOnly(vertices);
        Arcs = Array.AsReadOnly(arcs);
    }

    /// <summary>Ordered endpoints of the straight and circular segments, in millimetres.</summary>
    public IReadOnlyList<ModelVector3D> Vertices { get; }

    /// <summary>The circular segments in path order. Other consecutive vertex pairs form straight segments.</summary>
    public IReadOnlyList<ModelReinforcementArc> Arcs { get; }
}

/// <summary>A circular segment in a reinforcing bar centerline.</summary>
/// <param name="StartVertexIndex">The index of the first endpoint. The arc ends at the next vertex.</param>
/// <param name="Center">The center in model coordinates, in millimetres.</param>
/// <param name="Normal">The unit axis of positive rotation from the first endpoint.</param>
/// <param name="Radius">The centerline radius in millimetres.</param>
/// <param name="SweepRadians">The positive angle around the normal.</param>
public readonly record struct ModelReinforcementArc(int StartVertexIndex, ModelVector3D Center, ModelVector3D Normal,
    double Radius, double SweepRadians);
