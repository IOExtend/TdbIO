namespace TdbIO;

/// <summary>The two face boundaries of a base plate or plate-shaped cut operand in model coordinates.</summary>
public sealed class ModelPlateGeometry
{
    internal ModelPlateGeometry(double thickness, ModelVector3D normal, ModelVector3D[] negativeFace,
        ModelVector3D[] positiveFace, ModelPlateArc[]? arcs = null)
    {
        Thickness = thickness;
        Normal = normal;
        NegativeFace = Array.AsReadOnly(negativeFace);
        PositiveFace = Array.AsReadOnly(positiveFace);
        Arcs = arcs is null ? Array.Empty<ModelPlateArc>() : Array.AsReadOnly(arcs);
    }

    /// <summary>The thickness from the stored plate profile, in millimetres.</summary>
    public double Thickness { get; }

    /// <summary>The unit normal pointing from <see cref="NegativeFace"/> to <see cref="PositiveFace"/>.</summary>
    public ModelVector3D Normal { get; }

    /// <summary>The model-space contour at minus half the thickness, in boundary order.</summary>
    public IReadOnlyList<ModelVector3D> NegativeFace { get; }

    /// <summary>The model-space contour at plus half the thickness, in boundary order.</summary>
    public IReadOnlyList<ModelVector3D> PositiveFace { get; }

    /// <summary>The circular edges of both face boundaries, ordered by vertex index.</summary>
    public IReadOnlyList<ModelPlateArc> Arcs { get; }

    /// <summary>The single crossing formed when a straight chamfer extends beyond a neighboring side.</summary>
    public ModelPlateChamferCrossing? ChamferCrossing { get; internal init; }


    /// <summary>Resolves the boundary planes of a straight-edged convex plate or plate tool.</summary>
    /// <returns>The prism in model millimetres, or null for an unsupported contour.</returns>
    public ModelCutPrismGeometry? ResolveConvexPrismGeometry() => Internal.CutPrismReader.Read(this);
}

/// <summary>A circular corner edge of both plate faces.</summary>
/// <param name="StartVertexIndex">The start in either face boundary. The arc ends at the next vertex.</param>
/// <param name="Center">The model-space center on the stored midplane, in millimetres.
/// Offset it by half the plate thickness along the plate normal for the positive face and against it for the negative face.</param>
/// <param name="Radius">The stored corner radius in millimetres.</param>
/// <param name="SweepRadians">The signed sweep from the start vertex around the plate normal.</param>
public readonly record struct ModelPlateArc(int StartVertexIndex, ModelVector3D Center, double Radius, double SweepRadians);

/// <summary>A crossing shared by both face boundaries. The chamfer connects vertex 0 to vertex 1.</summary>
/// <param name="OtherEdgeStartVertexIndex">The start vertex of the intersected edge in boundary order.</param>
/// <param name="ChamferFraction">The crossing position along the chamfer from its start, between zero and one.</param>
public readonly record struct ModelPlateChamferCrossing(int OtherEdgeStartVertexIndex, double ChamferFraction);
