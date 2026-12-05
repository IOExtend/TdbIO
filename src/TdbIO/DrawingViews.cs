namespace TdbIO;

/// <summary>A reference from a drawing record to a model object.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored drawing record identifier.</param>
/// <param name="ViewNumber">The stored number of the containing view.</param>
/// <param name="ModelObjectGuid">The stored object GUID. The corresponding object may be absent from the current model.</param>
public readonly record struct DrawingModelObjectReference(long Offset, uint Id, uint ViewNumber, Guid ModelObjectGuid);

/// <summary>A view record of a drawing.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored record identifier.</param>
/// <param name="Number">The stored number used by view-local records.</param>
public readonly record struct DrawingView(long Offset, uint Id, uint Number);

/// <summary>A stored link from a drawing view to its label XML in the drawing's text section.</summary>
/// <param name="View">The view that stores the link.</param>
/// <param name="FieldOffset">The byte offset of the link relative to the view row flag.</param>
/// <param name="TextHeadId">The stored ID of the head of the text chain.</param>
public readonly record struct DrawingViewLabelLink(DrawingView View, int FieldOffset, uint TextHeadId);

/// <summary>A two-dimensional point stored in a drawing record.</summary>
/// <param name="X">The stored X coordinate.</param>
/// <param name="Y">The stored Y coordinate.</param>
public readonly record struct DrawingPoint2D(double X, double Y);

/// <summary>A three-dimensional point stored in a drawing record.</summary>
/// <param name="X">The stored X coordinate.</param>
/// <param name="Y">The stored Y coordinate.</param>
/// <param name="Z">The stored Z coordinate.</param>
public readonly record struct DrawingPoint3D(double X, double Y, double Z);

/// <summary>A stored coordinate system defined by its origin and two points on its axes.</summary>
/// <param name="Origin">The origin of the coordinate system.</param>
/// <param name="XAxisPoint">The stored point along the X axis from the origin.</param>
/// <param name="YAxisPoint">The stored point along the Y axis from the origin.</param>
public readonly record struct DrawingViewCoordinateSystem(DrawingPoint3D Origin, DrawingPoint3D XAxisPoint, DrawingPoint3D YAxisPoint)
{
    /// <summary>Transforms a point in the local XY plane into the coordinate space that stores this frame.</summary>
    /// <param name="point">Multipliers of the stored X and Y axis displacements.</param>
    /// <returns>The origin displaced by the given coordinates along both directions.</returns>
    /// <exception cref="InvalidOperationException">The resulting position is nonfinite.</exception>
    public DrawingPoint3D TransformPlanePoint(DrawingPoint2D point)
    {
        var result = new DrawingPoint3D(
            Origin.X + point.X * (XAxisPoint.X - Origin.X) + point.Y * (YAxisPoint.X - Origin.X),
            Origin.Y + point.X * (XAxisPoint.Y - Origin.Y) + point.Y * (YAxisPoint.Y - Origin.Y),
            Origin.Z + point.X * (XAxisPoint.Z - Origin.Z) + point.Y * (YAxisPoint.Z - Origin.Z));
        if (!double.IsFinite(result.X) || !double.IsFinite(result.Y) || !double.IsFinite(result.Z))
            throw new InvalidOperationException("The transformed drawing point must be finite.");
        return result;
    }
}

/// <summary>The stored X and Y ranges of a drawing view coordinate system.</summary>
/// <param name="MinX">The lower X coordinate.</param>
/// <param name="MaxX">The upper X coordinate.</param>
/// <param name="MinY">The lower Y coordinate.</param>
/// <param name="MaxY">The upper Y coordinate.</param>
public readonly record struct DrawingPlanarBounds(double MinX, double MaxX, double MinY, double MaxY);

/// <summary>The geometry and model object reference stored with a drawing view.</summary>
/// <param name="View">The view that owns this geometry.</param>
/// <param name="FirstCoordinateSystem">The first stored coordinate system, or null when all nine coordinates are zero.</param>
/// <param name="SecondCoordinateSystem">The second stored coordinate system, or null when all nine coordinates are zero.</param>
/// <param name="StoredScale">The scale value as stored in the view record.</param>
public readonly record struct DrawingViewGeometry(
    DrawingView View, DrawingViewCoordinateSystem? FirstCoordinateSystem,
    DrawingViewCoordinateSystem? SecondCoordinateSystem, double StoredScale)
{
    /// <summary>The X and Y bounds stored after the first coordinate system, or null when all four values are zero.</summary>
    public DrawingPlanarBounds? FirstPlanarBounds { get; init; }

    /// <summary>The X and Y bounds stored after the second coordinate system, or null when all four values are zero.</summary>
    public DrawingPlanarBounds? SecondPlanarBounds { get; init; }

    /// <summary>The stored GUID of the associated model object, or null when all GUID bytes are zero.</summary>
    public Guid? ModelObjectGuid { get; init; }

    /// <summary>The raw coordinate pair starting at offset 353 from the view row flag.</summary>
    public DrawingPoint2D Field353 { get; init; }

    /// <summary>The stored origin of the view in paper millimetres, also available as <see cref="Field353"/>.</summary>
    public DrawingPoint2D PaperOrigin => Field353;

    /// <summary>The raw coordinate pair starting at offset 1337 from the view row flag.</summary>
    public DrawingPoint2D Field1337 { get; init; }

    /// <summary>The stored gap left by each shortening interval, in paper millimetres.</summary>
    public double StoredShorteningGap { get; init; }

    /// <summary>Scales a point in view coordinates and translates it by the stored paper origin.</summary>
    /// <param name="point">The point in the displayed view coordinate plane.</param>
    /// <returns>The position in paper millimetres.</returns>
    /// <exception cref="InvalidOperationException">The stored scale is nonpositive or nonfinite, or the resulting position is nonfinite.</exception>
    public DrawingPoint2D ToPaperPoint(DrawingPoint2D point)
    {
        double scale = StoredScale;
        if (!double.IsFinite(scale) || scale <= 0)
            throw new InvalidOperationException("The stored scale must be positive and finite.");

        double x = scale < 1 ? point.X * scale : point.X / scale;
        double y = scale < 1 ? point.Y * scale : point.Y / scale;
        var result = new DrawingPoint2D(PaperOrigin.X + x, PaperOrigin.Y + y);
        if (!double.IsFinite(result.X) || !double.IsFinite(result.Y))
            throw new InvalidOperationException("The drawing paper point must be finite.");
        return result;
    }
}

/// <summary>A stored interval that shortens a view along its X axis.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored interval identifier within the drawing.</param>
/// <param name="ViewNumber">The stored number of the view to shorten.</param>
/// <param name="Field9">The raw value at offset 9 from the row flag.</param>
/// <param name="Field13">The raw value at offset 13 from the row flag.</param>
/// <param name="StartX">The start of the removed span, in original view coordinates.</param>
/// <param name="EndX">The end of the removed span, in original view coordinates.</param>
public readonly record struct DrawingViewShorteningInterval(long Offset, uint Id, uint ViewNumber, uint Field9,
    uint Field13, double StartX, double EndX);

/// <summary>The name of a stored view property preset and its assignment to a view.</summary>
/// <param name="View">The view resolved in this drawing.</param>
/// <param name="Link">The stored link to the text property.</param>
/// <param name="PresetName">The stored preset name, which may be empty.</param>
public readonly record struct DrawingViewPropertyPreset(DrawingView View, DrawingPropertyLink Link, string PresetName);

/// <summary>A stored link from a drawing record of type 264 to the drawing's text section.</summary>
/// <param name="RowOffset">The offset of the row flag in the unpacked file.</param>
/// <param name="FieldOffset">The offset of the link field relative to the row flag.</param>
/// <param name="ObjectId">The stored record identifier.</param>
/// <param name="ViewNumber">The stored number of the containing view.</param>
/// <param name="TextHeadId">The stored ID of the head of a text chain.</param>
public readonly record struct DrawingMarkTextLink(
    long RowOffset, int FieldOffset, uint ObjectId, uint ViewNumber, uint TextHeadId);
