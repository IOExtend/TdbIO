namespace TdbIO;

/// <summary>A stored text annotation with its position and optional text links.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored annotation identifier within the drawing.</param>
/// <param name="ViewNumber">The number of the containing view.</param>
/// <param name="StoredCode">The raw value at offset 17 from the row flag.</param>
/// <param name="Center">The stored center of the text frame in view coordinates.</param>
/// <param name="TextHeadId521">The text chain head ID at offset 521, or zero.</param>
/// <param name="TextHeadId585">The text chain head ID at offset 585, or zero.</param>
/// <param name="RawBody">The original row bytes following the row flag.</param>
public readonly record struct DrawingTextAnnotation(long Offset, uint Id, uint ViewNumber, uint StoredCode,
    DrawingPoint2D Center, uint TextHeadId521, uint TextHeadId585, ReadOnlyMemory<byte> RawBody);

/// <summary>A stored circular detail mark and its links to the detail view and labels.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored detail mark identifier within the drawing.</param>
/// <param name="ViewNumber">The number of the containing view.</param>
/// <param name="DetailViewNumber">The stored number of the detail view.</param>
/// <param name="FirstBoundaryPoint">The first endpoint of the stored diameter in paper millimetres within the view.</param>
/// <param name="SecondBoundaryPoint">The second endpoint of the stored diameter in the same coordinates.</param>
/// <param name="LabelPoint">The stored starting point of the label line in the same coordinates.</param>
/// <param name="MarkTextHeadId">The text chain head ID for the detail mark's label.</param>
/// <param name="DetailNameTextHeadId">The text chain head ID for the detail view's name label.</param>
/// <param name="DetailScaleTextHeadId">The text chain head ID for the detail view's scale label.</param>
/// <param name="RawBody">The original row bytes following the row flag.</param>
public readonly record struct DrawingDetailMark(long Offset, uint Id, uint ViewNumber, uint DetailViewNumber,
    DrawingPoint2D FirstBoundaryPoint, DrawingPoint2D SecondBoundaryPoint, DrawingPoint2D LabelPoint,
    uint MarkTextHeadId, uint DetailNameTextHeadId, uint DetailScaleTextHeadId, ReadOnlyMemory<byte> RawBody)
{
    /// <summary>The midpoint of the stored diameter.</summary>
    public DrawingPoint2D Center => new(FirstBoundaryPoint.X / 2 + SecondBoundaryPoint.X / 2,
        FirstBoundaryPoint.Y / 2 + SecondBoundaryPoint.Y / 2);

    /// <summary>The radius in paper millimetres, measured from the stored diameter.</summary>
    public double Radius => double.Hypot(FirstBoundaryPoint.X / 2 - SecondBoundaryPoint.X / 2,
        FirstBoundaryPoint.Y / 2 - SecondBoundaryPoint.Y / 2);
}

/// <summary>A stored association of a text annotation with two model plane labels.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored link identifier within the drawing.</param>
/// <param name="AnnotationId">The stored identifier of the text annotation.</param>
/// <param name="StoredCode">The raw value at offset 9 from the row flag.</param>
/// <param name="First">The first stored model GUID and plane name text chain head.</param>
/// <param name="Second">The second stored model GUID and plane name text chain head.</param>
/// <param name="Field53">The raw value at offset 53 from the row flag.</param>
/// <param name="Field57">The raw double at offset 57 from the row flag.</param>
public readonly record struct DrawingAnnotationPlaneLink(long Offset, uint Id, uint AnnotationId, uint StoredCode,
    DrawingModelObjectLabelReference First, DrawingModelObjectLabelReference Second, uint Field53, double Field57);
