namespace TdbIO;

/// <summary>A model grid plane with its stored label, origin and direction vectors.</summary>
/// <param name="Id">The model object identifier of the grid plane.</param>
/// <param name="Label">The label stored for the grid plane.</param>
/// <param name="CoordinateSystem">The stored origin and length from the plane's coordinate system row.</param>
/// <param name="Axes">The stored direction vectors, in the order given by the file.</param>
public readonly record struct GridPlaneGeometry(int Id, string Label, CoordsysRow CoordinateSystem, CoordsysAxesRow Axes)
{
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

    private static ModelVector3D FromOrigin(DrawingPoint3D point, DrawingPoint3D origin) =>
        new(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z);

    private static ModelVector3D Cross(ModelVector3D a, ModelVector3D b) =>
        new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    private static double Dot(ModelVector3D a, ModelVector3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
}
