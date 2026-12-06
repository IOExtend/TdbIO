namespace TdbIO.Internal;

internal static class RectangularPolybeamGeometryReader
{
    internal static ModelRectangularPolybeamGeometry? Read(ModelPart part, bool applyFittings)
    {
        if (part is not { PolybeamPath: { Vertices.Count: 2 } path, RectangularSection: { } section,
            PolybeamRectangularPlacement: { } placement })
            return null;

        var center = path.Arc.Center;
        var delta = Difference(path.Vertices[0], center);
        double radius = path.Arc.Radius + placement.RadialOffset;
        double inner = radius - section.Width / 2;
        double outer = radius + section.Width / 2;
        double baseElevation = center.Z + (placement.HeightOffset - section.Height / 2);
        double sweep = path.Arc.SweepRadians;
        if (new ModelVector3D(delta.X, delta.Y, 0).Unit() is not { } radial ||
            !(outer > inner && inner > 0 && double.IsFinite(outer)) ||
            !(section.Height > 0 && double.IsFinite(section.Height) && double.IsFinite(baseElevation)) ||
            !(sweep > 0 && sweep < Math.Tau))
            return null;

        var geometry = new ModelRectangularPolybeamGeometry(new(center.X, center.Y, baseElevation), radial,
            section.Height, new(inner, 0, sweep), new(outer, 0, sweep), false);
        return applyFittings ? Fit(part.PlaneOperations, path, geometry) : geometry;
    }

    private static ModelRectangularPolybeamGeometry Fit(IReadOnlyList<ModelPlaneOperation> operations,
        ModelPolybeamPath path, ModelRectangularPolybeamGeometry stock)
    {
        const double endpointTolerance = 0.001;
        var inside = stock.InnerBoundary;
        var outside = stock.OuterBoundary;
        var radial = stock.ReferenceRadial;
        var tangent = new ModelVector3D(-radial.Y, radial.X, 0);
        bool firstFit = false, lastFit = false;
        foreach (var operation in operations)
        {
            if (!operation.IsFitting || Math.Abs(operation.Normal.Z) > 1e-8 ||
                new ModelVector3D(operation.Normal.X, operation.Normal.Y, 0).Unit() is not { } normal)
                continue;

            var origin = operation.Origin;
            bool first = Math.Abs(Difference(path.Vertices[0], origin).Dot(normal)) <= endpointTolerance;
            bool last = Math.Abs(Difference(path.Vertices[1], origin).Dot(normal)) <= endpointTolerance;
            if (first == last)
                continue;

            if (first ? firstFit : lastFit)
                return stock;

            double phase = Math.Atan2(tangent.Dot(normal), radial.Dot(normal));
            double distance = Difference(origin, path.Arc.Center).Dot(normal);
            if (FitArc(inside, first, phase, distance) is not { } nextInside ||
                FitArc(outside, first, phase, distance) is not { } nextOutside)
                return stock;

            inside = nextInside;
            outside = nextOutside;
            firstFit |= first;
            lastFit |= last;
        }

        return stock with { InnerBoundary = inside, OuterBoundary = outside, HasEndFitting = firstFit || lastFit };
    }

    private static ModelPolybeamBoundaryArc? FitArc(ModelPolybeamBoundaryArc arc, bool first, double phase, double distance)
    {
        double relativeDistance = distance / arc.Radius;
        if (!(Math.Abs(relativeDistance) < 1))
            return null;

        double angle = Math.Acos(relativeDistance);
        double anchor = first ? arc.StartAngleRadians : arc.EndAngleRadians;
        double a = Math.IEEERemainder(phase + angle - anchor, Math.Tau);
        double b = Math.IEEERemainder(phase - angle - anchor, Math.Tau);
        double fitted = anchor + (Math.Abs(a) < Math.Abs(b) ? a : b);
        double other = anchor + (Math.Abs(a) < Math.Abs(b) ? b : a);
        double start = first ? fitted : arc.StartAngleRadians;
        double end = first ? arc.EndAngleRadians : fitted;
        // The second intersection must be outside the retained arc.
        double otherAfterStart = start + ((other - start) % Math.Tau + Math.Tau) % Math.Tau;
        return end > start && end < otherAfterStart && end - start < Math.Tau
            ? new(arc.Radius, start, end)
            : null;
    }

    private static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
}
