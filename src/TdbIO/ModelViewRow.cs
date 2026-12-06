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

    internal const int LegacyRowSize = 1376;
    internal const int CurrentRowSize = 1416;
    internal const int NameOffset = 640;
    internal const int NameWidth = 84;
    internal const int RepresentationOffset = 852;
    internal const int FilterOffset = 1109;
    internal const int SettingsNameWidth = 257;

    /// <summary>Decodes a saved model view with the text encoding of its source row.</summary>
    /// <exception cref="InvalidDataException">The row layout or its name or coordinates are invalid.</exception>
    public static ModelViewRow Decode(TableRow row)
    {
        var body = row.Body.Span;
        if (body.Length is not (LegacyRowSize or CurrentRowSize))
            throw FormatError.At("the model view row has an unsupported size", row.Offset);
        if (Bytes.I32(body, 0) != TableKey)
            throw FormatError.At("the model view row type does not match table 251", row.Offset + 1);

        try
        {
            return new ModelViewRow(Bytes.I32(body, 4), Bytes.Text(body, NameOffset, NameWidth, row.TextEncoding, row.Text?.CodePage),
                ReadCoordinate(body, 32), ReadCoordinate(body, 40),
                ReadVector(body, 64), ReadVector(body, 88), ReadVector(body, 264), ReadVector(body, 288),
                ReadVector(body, 552), ReadVector(body, 576))
            {
                ViewAxisZ = ReadVector(body, 112),
                ViewOrigin = ReadVector(body, 136),
                DisplayAxisZ = ReadVector(body, 312),
                DisplayOrigin = ReadVector(body, 336),
                DisplayOrientation = Bytes.I32(body, 20) switch
                {
                    0 or 2 => ModelViewDisplayOrientation.ViewPlane,
                    1 => ModelViewDisplayOrientation.ThreeDimensional,
                    _ => ModelViewDisplayOrientation.Unknown,
                },
                Projection = (Bytes.U32(body, 808) & 0x03) switch
                {
                    1 => ModelViewProjection.Orthographic,
                    2 => ModelViewProjection.Perspective,
                    _ => ModelViewProjection.Unknown,
                },
                FilterName = Bytes.Text(body, FilterOffset, SettingsNameWidth, row.TextEncoding, row.Text?.CodePage),
                RepresentationName = Bytes.Text(body, RepresentationOffset, SettingsNameWidth, row.TextEncoding, row.Text?.CodePage),
                Visibility = ModelViewVisibility.Decode(body),
            };
        }
        catch (InvalidDataException e) when (e.Data[FormatError.OffsetKey] is long inner)
        {
            throw FormatError.At(FormatError.WithoutOffset(e.Message), row.Offset + 1 + inner, e.InnerException ?? e);
        }
    }

    private static ModelVector3D ReadVector(ReadOnlySpan<byte> body, int offset) =>
        new(ReadCoordinate(body, offset), ReadCoordinate(body, offset + 8), ReadCoordinate(body, offset + 16));

    private static double ReadCoordinate(ReadOnlySpan<byte> body, int offset)
    {
        double value = Bytes.F64(body, offset);
        if (!double.IsFinite(value))
            throw FormatError.At("the model view coordinate or depth must be finite", offset);
        return value;
    }
}
