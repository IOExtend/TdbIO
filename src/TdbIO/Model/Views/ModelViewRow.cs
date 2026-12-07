using TdbIO.Internal;

namespace TdbIO;

/// <summary>The saved projection of a model view.</summary>
public enum ModelViewProjection
{
    /// <summary>The saved projection code is absent or unrecognized.</summary>
    Unknown,
    /// <summary>Parallel projection.</summary>
    Orthographic,
    /// <summary>Perspective projection.</summary>
    Perspective,
}

/// <summary>The coordinate system selected as the saved display orientation.</summary>
public enum ModelViewDisplayOrientation
{
    /// <summary>The stored orientation code is unrecognized.</summary>
    Unknown,
    /// <summary>The display is aligned with the saved view plane.</summary>
    ViewPlane,
    /// <summary>The display uses its saved 3D axes.</summary>
    ThreeDimensional,
}

/// <summary>Two parallel view-depth boundaries expressed in model coordinates.</summary>
/// <param name="Normal">Unit normal of the view plane, in the positive depth direction.</param>
/// <param name="MinOffset">The lower dot product with the normal, in millimetres.</param>
/// <param name="MaxOffset">The upper dot product with the normal, in millimetres.</param>
public readonly record struct ModelViewDepthRange(ModelVector3D Normal, double MinOffset, double MaxOffset);

/// <summary>A saved model view record from table 251. The view and display axes are stored separately.</summary>
/// <param name="Id">The local identifier of the view.</param>
/// <param name="Name">The saved name, which can be empty.</param>
/// <param name="DepthUp">The view depth above its plane, in millimetres.</param>
/// <param name="DepthDown">The view depth below its plane, in millimetres.</param>
/// <param name="ViewAxisX">The X axis of the view coordinate system.</param>
/// <param name="ViewAxisY">The Y axis of the view coordinate system.</param>
/// <param name="DisplayAxisX">The X axis of the display coordinate system.</param>
/// <param name="DisplayAxisY">The Y axis of the display coordinate system.</param>
/// <param name="WorkAreaMin">The minimum corner of the saved work area, in millimetres.</param>
/// <param name="WorkAreaMax">The maximum corner of the saved work area, in millimetres.</param>
public readonly record struct ModelViewRow(int Id, string Name, double DepthUp, double DepthDown,
    ModelVector3D ViewAxisX, ModelVector3D ViewAxisY, ModelVector3D DisplayAxisX, ModelVector3D DisplayAxisY,
    ModelVector3D WorkAreaMin, ModelVector3D WorkAreaMax)
{
    /// <summary>The keyed section of saved model views.</summary>
    public const int TableKey = 251;

    /// <summary>The stored Z axis of the view coordinate system.</summary>
    public ModelVector3D? ViewAxisZ { get; init; }

    /// <summary>The origin of the saved view plane, in model millimetres.</summary>
    public ModelVector3D? ViewOrigin { get; init; }

    /// <summary>The stored Z axis of the display coordinate system.</summary>
    public ModelVector3D? DisplayAxisZ { get; init; }

    /// <summary>The stored origin of the display coordinate system, in model millimetres.</summary>
    public ModelVector3D? DisplayOrigin { get; init; }

    /// <summary>The saved projection of the view.</summary>
    public ModelViewProjection Projection { get; init; }

    /// <summary>The saved choice of view plane or 3D display orientation.</summary>
    public ModelViewDisplayOrientation DisplayOrientation { get; init; }

    /// <summary>The name of the saved object group filter, or an empty string.</summary>
    public string FilterName { get; init; } = string.Empty;

    /// <summary>The name of the saved object representation, or an empty string.</summary>
    public string RepresentationName { get; init; } = string.Empty;

    /// <summary>The saved object visibility settings, when available.</summary>
    public ModelViewVisibility? Visibility { get; init; }

    /// <summary>Selects the directions used for the saved display orientation.</summary>
    public (ModelVector3D AxisX, ModelVector3D AxisY) GetActiveDisplayAxes() =>
        DisplayOrientation == ModelViewDisplayOrientation.ViewPlane
            ? (ViewAxisX, ViewAxisY)
            : (DisplayAxisX, DisplayAxisY);

    /// <summary>Resolves the depth interval along the normal of the saved view plane.</summary>
    /// <returns>The depth range, or null if the plane or the depths cannot define finite boundaries.</returns>
    public ModelViewDepthRange? GetDepthRange()
    {
        if (ViewOrigin is not { } origin || DepthDown < 0 || DepthUp < 0 ||
            ViewAxisX.Cross(ViewAxisY).Unit() is not { } normal)
            return null;

        double offset = origin.Dot(normal);
        double lower = offset - DepthDown;
        double upper = offset + DepthUp;
        return double.IsFinite(lower) && double.IsFinite(upper) ? new(normal, lower, upper) : null;
    }

    /// <summary>Returns the saved work area in millimetres, clipped when the depth boundaries are axis-aligned.</summary>
    /// <remarks>A disjoint depth interval yields inverted limits on the clipped axis.</remarks>
    public (ModelVector3D Min, ModelVector3D Max) GetAxisAlignedWorkArea()
    {
        var min = WorkAreaMin;
        var max = WorkAreaMax;
        if (GetDepthRange() is not { } depth) return (min, max);

        var normal = depth.Normal;
        var (lower, upper) = normal.X + normal.Y + normal.Z > 0
            ? (depth.MinOffset, depth.MaxOffset)
            : (-depth.MaxOffset, -depth.MinOffset);
        if (normal is { Y: 0, Z: 0 })
            return (min with { X = Math.Max(min.X, lower) }, max with { X = Math.Min(max.X, upper) });
        if (normal is { X: 0, Z: 0 })
            return (min with { Y = Math.Max(min.Y, lower) }, max with { Y = Math.Min(max.Y, upper) });
        if (normal is { X: 0, Y: 0 })
            return (min with { Z = Math.Max(min.Z, lower) }, max with { Z = Math.Min(max.Z, upper) });
        return (min, max);
    }

    /// <summary>Decodes a saved model view with the text encoding of its source row.</summary>
    /// <exception cref="InvalidDataException">The row layout or its name or coordinates are invalid.</exception>
    public static ModelViewRow Decode(TableRow row) => ModelViewReader.Decode(row);
}
