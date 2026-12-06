namespace TdbIO;

/// <summary>A rectangular grid definition with its saved placement and member planes.</summary>
/// <param name="Definition">The saved coordinates, labels and line extension defaults.</param>
/// <param name="CoordinateSystem">The grid's model origin row, when uniquely resolved.</param>
/// <param name="Axes">The grid's stored direction row, when uniquely resolved.</param>
/// <param name="Planes">The member planes, in plane label table order.</param>
public sealed record RectangularGridGeometry(GridDefinitionRow Definition, CoordsysRow? CoordinateSystem,
    CoordsysAxesRow? Axes, IReadOnlyList<GridPlaneGeometry> Planes);
