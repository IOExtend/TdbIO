namespace TdbIO;

/// <summary>The four saved extensions beyond the unextended plane, in millimetres.</summary>
/// <param name="Left">Extension in the negative first direction.</param>
/// <param name="Right">Extension in the positive first direction.</param>
/// <param name="Below">Extension in the negative second direction.</param>
/// <param name="Above">Extension in the positive second direction.</param>
public readonly record struct GridPlaneExtensions(double Left, double Right, double Below, double Above);

/// <summary>A model grid plane with its stored label, origin and direction vectors.</summary>
/// <param name="Id">The model object identifier of the grid plane.</param>
/// <param name="Label">The label stored for the grid plane.</param>
/// <param name="CoordinateSystem">The stored origin and length from the plane's coordinate system row.</param>
/// <param name="Axes">The stored direction vectors, in the order given by the file.</param>
public readonly record struct GridPlaneGeometry(int Id, string Label, CoordsysRow CoordinateSystem, CoordsysAxesRow Axes)
{
    /// <summary>The parent grid object identifier, or null when the saved links do not identify a unique grid.</summary>
    public int? GridId { get; init; }

    /// <summary>The stored span along the second direction, or null when the extent row is absent.
    /// <see cref="CoordsysRow.Length"/> is the span along the first direction.</summary>
    public double? SecondLength { get; init; }

    /// <summary>The stored grid plane extensions, when loaded from DB1.</summary>
    public GridPlaneExtensions? Extensions { get; init; }

    /// <summary>Returns the four corners of the saved finite plane in model millimetres.</summary>
    /// <returns>The corner at the stored origin, the first-direction corner, the opposite corner,
    /// and the second-direction corner, in perimeter order. Null when the spans or directions
    /// do not form a finite perimeter.</returns>
    public (ModelVector3D Origin, ModelVector3D FirstEnd, ModelVector3D Opposite, ModelVector3D SecondEnd)? GetBoundary()
    {
        double firstLength = CoordinateSystem.Length;
        if (SecondLength is not double secondLength || !(firstLength > 0 && secondLength > 0) ||
            !double.IsFinite(firstLength) || !double.IsFinite(secondLength))
            return null;

        var first = Axes.FirstDirection;
        var second = Axes.SecondDirection;
        if (first.Cross(second).Unit() is null) return null;

        var origin = new ModelVector3D(CoordinateSystem.X, CoordinateSystem.Y, CoordinateSystem.Z);
        var firstEnd = PointAt(firstLength, 0);
        var opposite = PointAt(firstLength, secondLength);
        var secondEnd = PointAt(0, secondLength);
        if (!IsFinite(origin) || !IsFinite(firstEnd) || !IsFinite(opposite) || !IsFinite(secondEnd) ||
            origin == firstEnd || origin == secondEnd || origin == opposite ||
            firstEnd == secondEnd || firstEnd == opposite || secondEnd == opposite)
            return null;

        return (origin, firstEnd, opposite, secondEnd);

        ModelVector3D PointAt(double u, double v) =>
            new(origin.X + u * first.X + v * second.X, origin.Y + u * first.Y + v * second.Y,
                origin.Z + u * first.Z + v * second.Z);
    }

    /// <summary>Returns the horizontal axis of a vertical grid plane, in model millimetres.</summary>
    /// <returns>A segment at the unextended base elevation, including both horizontal extensions.
    /// Null for a plane without vertical axes or usable geometry.</returns>
    public (ModelVector3D Start, ModelVector3D End)? GetPlanAxis()
    {
        var first = Axes.FirstDirection;
        var second = Axes.SecondDirection;
        double span = CoordinateSystem.Length;
        if (Extensions is not { } extensions || first.Z != 0 || first == default ||
            second.X != 0 || second.Y != 0 || Math.Abs(second.Z) != 1 || !double.IsFinite(span) || span <= 0)
            return null;

        double z = CoordinateSystem.Z + extensions.Below * second.Z;
        var start = new ModelVector3D(CoordinateSystem.X, CoordinateSystem.Y, z);
        var end = new ModelVector3D(start.X + first.X * span, start.Y + first.Y * span, z);
        if (!IsFinite(start) || !IsFinite(end) || start == end)
            return null;

        return (start, end);
    }

    /// <summary>Intersects the grid plane with the supplied view plane and clips the result to the view bounds.</summary>
    /// <param name="frame">The drawing view coordinate system in which to express the segment.</param>
    /// <param name="bounds">The clipping rectangle in the supplied frame.</param>
    /// <returns>A segment in view coordinates, or null when there is no unique intersection in the bounds.
    /// A tangent at a corner gives a segment with identical endpoints.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The clipping bounds are nonfinite or reversed.</exception>
    /// <exception cref="InvalidOperationException">The intersection coefficients are nonfinite.</exception>
    public DrawingLineSegment? IntersectView(DrawingViewCoordinateSystem frame, DrawingPlanarBounds bounds)
    {
        if (!double.IsFinite(bounds.MinX) || !double.IsFinite(bounds.MaxX) ||
            !double.IsFinite(bounds.MinY) || !double.IsFinite(bounds.MaxY) ||
            bounds.MinX > bounds.MaxX || bounds.MinY > bounds.MaxY)
            throw new ArgumentOutOfRangeException(nameof(bounds), "View bounds must be finite and ordered.");

        ModelVector3D normal = Cross(Axes.FirstDirection, Axes.SecondDirection);
        ModelVector3D xAxis = FromOrigin(frame.XAxisPoint, frame.Origin);
        ModelVector3D yAxis = FromOrigin(frame.YAxisPoint, frame.Origin);
        ModelVector3D relativeOrigin = FromOrigin(new DrawingPoint3D(CoordinateSystem.X, CoordinateSystem.Y, CoordinateSystem.Z),
            frame.Origin);
        double x = Dot(normal, xAxis);
        double y = Dot(normal, yAxis);
        double distance = Dot(normal, relativeOrigin);
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(distance))
            throw new InvalidOperationException("View intersection coefficients must be finite.");
        if ((x == 0 && y == 0) || Cross(xAxis, yAxis) == default) return null;

        // Solve for the coordinate with the larger coefficient so the clipping slope has magnitude at most one.
        bool inputIsX = Math.Abs(x) <= Math.Abs(y);
        double divisor = inputIsX ? y : x;
        double slope = -(inputIsX ? x : y) / divisor;
        double intercept = distance / divisor;
        double start = inputIsX ? bounds.MinX : bounds.MinY;
        double end = inputIsX ? bounds.MaxX : bounds.MaxY;
        double lower = inputIsX ? bounds.MinY : bounds.MinX;
        double upper = inputIsX ? bounds.MaxY : bounds.MaxX;

        if (!double.IsFinite(intercept)) return null;
        if (slope == 0)
        {
            if (intercept < lower || intercept > upper) return null;
        }
        else
        {
            double firstEdge = (lower - intercept) / slope;
            double secondEdge = (upper - intercept) / slope;
            start = Math.Max(start, Math.Min(firstEdge, secondEdge));
            end = Math.Min(end, Math.Max(firstEdge, secondEdge));
            if (start > end) return null;
        }

        double first = Math.Clamp(Math.FusedMultiplyAdd(slope, start, intercept), lower, upper);
        double second = Math.Clamp(Math.FusedMultiplyAdd(slope, end, intercept), lower, upper);
        return inputIsX
            ? new DrawingLineSegment(new(start, first), new(end, second))
            : new DrawingLineSegment(new(first, start), new(second, end));
    }

    /// <summary>Intersects the saved rectangular grid plane with the view and clips it to the view bounds.</summary>
    /// <param name="frame">The drawing view coordinate system in which to express the segment.</param>
    /// <param name="bounds">The clipping rectangle in the supplied frame.</param>
    /// <returns>A segment within both rectangles, or null when they have no unique intersection.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The clipping bounds are nonfinite or reversed.</exception>
    /// <exception cref="InvalidOperationException">A plane span is missing or invalid, or the calculation is nonfinite.</exception>
    public DrawingLineSegment? IntersectFiniteView(DrawingViewCoordinateSystem frame, DrawingPlanarBounds bounds)
    {
        double firstLength = CoordinateSystem.Length;
        if (SecondLength is not double secondLength ||
            !double.IsFinite(firstLength) || !double.IsFinite(secondLength) || firstLength < 0 || secondLength < 0)
            throw new InvalidOperationException("Both grid plane spans must be available, finite and nonnegative.");

        if (IntersectView(frame, bounds) is not { } line) return null;

        ModelVector3D normal = Cross(Axes.FirstDirection, Axes.SecondDirection);
        double normalSquared = Dot(normal, normal);
        if (!double.IsFinite(normalSquared) || normalSquared <= 0)
            throw new InvalidOperationException("The grid plane basis cannot be used to clip the line.");

        var planeOrigin = new DrawingPoint3D(CoordinateSystem.X, CoordinateSystem.Y, CoordinateSystem.Z);
        ModelVector3D viewOrigin = FromOrigin(frame.Origin, planeOrigin);
        ModelVector3D xAxis = FromOrigin(frame.XAxisPoint, frame.Origin);
        ModelVector3D yAxis = FromOrigin(frame.YAxisPoint, frame.Origin);
        ModelVector3D from = ViewDisplacement(line.Start, viewOrigin, xAxis, yAxis);
        ModelVector3D to = ViewDisplacement(line.End, viewOrigin, xAxis, yAxis);
        ModelVector3D firstDual = Cross(Axes.SecondDirection, normal);
        ModelVector3D secondDual = Cross(normal, Axes.FirstDirection);

        double start = 0;
        double end = 1;
        if (!ClipSpan(Dot(firstDual, from) / normalSquared, Dot(firstDual, to) / normalSquared, firstLength, ref start, ref end) ||
            !ClipSpan(Dot(secondDual, from) / normalSquared, Dot(secondDual, to) / normalSquared, secondLength, ref start, ref end))
            return null;

        return new DrawingLineSegment(PointAlong(line, start), PointAlong(line, end));
    }

    private static ModelVector3D ViewDisplacement(DrawingPoint2D point, ModelVector3D origin,
        ModelVector3D xAxis, ModelVector3D yAxis) =>
        new(origin.X + point.X * xAxis.X + point.Y * yAxis.X, origin.Y + point.X * xAxis.Y + point.Y * yAxis.Y,
            origin.Z + point.X * xAxis.Z + point.Y * yAxis.Z);

    private static bool ClipSpan(double from, double to, double length, ref double start, ref double end)
    {
        double span = to - from;
        if (!double.IsFinite(from) || !double.IsFinite(to) || !double.IsFinite(span))
            throw new InvalidOperationException("Grid plane line coordinates must be finite.");
        if (span == 0) return from >= 0 && from <= length;

        double first = -from / span;
        double second = (length - from) / span;
        start = Math.Max(start, Math.Min(first, second));
        end = Math.Min(end, Math.Max(first, second));
        return start <= end;
    }

    private static DrawingPoint2D PointAlong(DrawingLineSegment line, double offset) =>
        new(Math.FusedMultiplyAdd(line.End.X - line.Start.X, offset, line.Start.X),
            Math.FusedMultiplyAdd(line.End.Y - line.Start.Y, offset, line.Start.Y));

    private static ModelVector3D FromOrigin(DrawingPoint3D point, DrawingPoint3D origin) =>
        new(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z);

    private static ModelVector3D Cross(ModelVector3D a, ModelVector3D b) =>
        new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    private static double Dot(ModelVector3D a, ModelVector3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static bool IsFinite(ModelVector3D value) =>
        double.IsFinite(value.X) && double.IsFinite(value.Y) && double.IsFinite(value.Z);
}
