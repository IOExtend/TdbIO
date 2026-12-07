using System.Text.Json.Serialization;

namespace TdbIO;

/// <summary>A view header in the graphic data of a drawing snapshot.</summary>
/// <param name="Offset">The byte offset of the view tag in the snapshot.</param>
/// <param name="Id">The stored view ID. The snapshot can contain reserved view IDs.</param>
/// <param name="PaperOrigin">The stored origin of the view in paper millimetres.</param>
/// <param name="StoredScale">The view scale as stored in the snapshot.</param>
/// <param name="StoredObjectCount">The object count in the header. An object can have multiple graphic records.</param>
/// <param name="ContentOffset">The snapshot offset immediately after the view header.</param>
public readonly record struct DrawingSnapshotViewHeader(long Offset, int Id, DrawingPoint2D PaperOrigin,
    double StoredScale, uint StoredObjectCount, long ContentOffset)
{
    /// <summary>The stored view coordinate system with its original axis points, or null if all nine values are zero.</summary>
    public DrawingViewCoordinateSystem? CoordinateSystem { get; internal init; }

    /// <summary>The shortening gap in paper millimetres for layout 0x78, or null for other layouts.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? StoredShorteningGap { get; internal init; }

    /// <summary>Moves a view-relative paper point into sheet coordinates in millimetres.</summary>
    /// <param name="point">A graphic point relative to this view, in paper millimetres.</param>
    /// <exception cref="InvalidOperationException">The resulting sheet position is nonfinite.</exception>
    public DrawingPoint2D ToPaperPoint(DrawingPoint2D point)
    {
        var result = new DrawingPoint2D(PaperOrigin.X + point.X, PaperOrigin.Y + point.Y);
        if (!double.IsFinite(result.X) || !double.IsFinite(result.Y))
            throw new InvalidOperationException("The snapshot paper position must be finite.");
        return result;
    }

    /// <summary>Maps a view-relative paper point onto the stored view plane in model coordinates.</summary>
    /// <param name="point">A graphic point relative to this view, in paper millimetres.</param>
    /// <returns>A point in model millimetres, or null when the view has no coordinate system.</returns>
    /// <exception cref="InvalidOperationException">The stored axes or scale are unusable, or the result is nonfinite.</exception>
    public DrawingPoint3D? ToModelPlanePoint(DrawingPoint2D point)
    {
        if (CoordinateSystem is not { } frame) return null;
        if (!double.IsFinite(StoredScale) || StoredScale <= 0)
            throw new InvalidOperationException("The stored snapshot scale must be positive and finite.");

        DrawingPoint3D x = UnitAxis(frame.Origin, frame.XAxisPoint);
        DrawingPoint3D y = UnitAxis(frame.Origin, frame.YAxisPoint);
        if (x.Y * y.Z == x.Z * y.Y && x.Z * y.X == x.X * y.Z && x.X * y.Y == x.Y * y.X)
            throw new InvalidOperationException("The stored snapshot axes must span a plane.");

        double modelX = point.X * StoredScale;
        double modelY = point.Y * StoredScale;
        var result = new DrawingPoint3D(frame.Origin.X + modelX * x.X + modelY * y.X,
            frame.Origin.Y + modelX * x.Y + modelY * y.Y,
            frame.Origin.Z + modelX * x.Z + modelY * y.Z);
        if (!double.IsFinite(result.X) || !double.IsFinite(result.Y) || !double.IsFinite(result.Z))
            throw new InvalidOperationException("The snapshot model position must be finite.");
        return result;
    }

    private static DrawingPoint3D UnitAxis(DrawingPoint3D origin, DrawingPoint3D endpoint)
    {
        double x = endpoint.X - origin.X;
        double y = endpoint.Y - origin.Y;
        double z = endpoint.Z - origin.Z;
        double length = double.Hypot(double.Hypot(x, y), z);
        if (!double.IsFinite(length) || length == 0)
            throw new InvalidOperationException("The stored snapshot axis length must be positive and finite.");
        return new DrawingPoint3D(x / length, y / length, z / length);
    }
}
