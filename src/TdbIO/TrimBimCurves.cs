namespace TdbIO;

/// <summary>A saved set of line segments and circular arcs in local coordinates.</summary>
/// <param name="CurveSetIndex">The index in the curve set vector.</param>
/// <param name="Segments">The stored line segments in vector order.</param>
/// <param name="Arcs">The stored analytic arcs in vector order.</param>
public readonly record struct TrimBimCurveSet(int CurveSetIndex, IEnumerable<TrimBimLineSegment> Segments,
    IEnumerable<TrimBimCircularArc> Arcs);

/// <summary>A saved line segment, with coincident endpoints for a point.</summary>
/// <param name="Start">The first endpoint in curve set coordinates.</param>
/// <param name="End">The second endpoint in curve set coordinates.</param>
public readonly record struct TrimBimLineSegment(ModelVector3D Start, ModelVector3D End);

/// <summary>A saved circular arc in curve set coordinates.</summary>
/// <param name="Center">The center of the circle.</param>
/// <param name="Normal">The plane normal defining the positive direction of rotation.</param>
/// <param name="StartDirection">The direction from the center to the first point of the arc.</param>
/// <param name="Radius">The circle radius, in metres for IFC caches.</param>
/// <param name="SweepRadians">The signed angle from the starting direction, in radians.</param>
public readonly record struct TrimBimCircularArc(ModelVector3D Center, ModelVector3D Normal, ModelVector3D StartDirection,
    float Radius, float SweepRadians);

/// <summary>A saved instance of a curve set in the local coordinates of a source object.</summary>
/// <param name="ObjectIndex">The index in the object placement vector.</param>
/// <param name="CurveSetIndex">The index in the curve set vector.</param>
/// <param name="Origin">The origin of the instance in the object's coordinates.</param>
/// <param name="AxisX">The stored curve set X direction in the object's coordinates.</param>
/// <param name="AxisY">The stored curve set Y direction in the object's coordinates.</param>
public readonly record struct TrimBimCurveSetInstance(int ObjectIndex, int CurveSetIndex, ModelVector3D Origin,
    ModelVector3D AxisX, ModelVector3D AxisY)
{
    /// <summary>The stored instance color and alpha, or null when the appearance palette is empty.</summary>
    public TrimBimColor? Color { get; init; }

    /// <summary>The saved geometry layer name, or null when the layer vector is absent or empty.</summary>
    public string? LayerName { get; init; }
}
