namespace TdbIO;

/// <summary>A model grid plane with its stored label, origin and direction vectors.</summary>
/// <param name="Id">The model object identifier of the grid plane.</param>
/// <param name="Label">The label stored for the grid plane.</param>
/// <param name="CoordinateSystem">The stored origin and length from the plane's coordinate system row.</param>
/// <param name="Axes">The stored direction vectors, in the order given by the file.</param>
public readonly record struct GridPlaneGeometry(int Id, string Label, CoordsysRow CoordinateSystem, CoordsysAxesRow Axes);
