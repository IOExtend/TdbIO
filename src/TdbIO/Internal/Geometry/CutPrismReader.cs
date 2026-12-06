namespace TdbIO.Internal;

internal static class CutPrismReader
{
    private const double PlaneTolerance = 1e-6;

    internal static ModelCutPrismGeometry? Read(ModelPlateGeometry tool)
    {
        if (tool.ChamferCrossing is not null || tool.Arcs.Count != 0 || tool.NegativeFace.Count < 3)
            return null;

        var loop = tool.NegativeFace;
        var origin = loop[0];
        var end = tool.PositiveFace[0];
        var axis = tool.Normal;
        double depth = Difference(end, origin).Dot(axis);
        if (!(depth > 0) || !double.IsFinite(depth))
            return null;

        var center = default(ModelVector3D);
        foreach (var point in loop)
            center = Offset(center, Difference(point, origin), 1);
        center = Offset(origin, center, 1.0 / loop.Count);

        var sides = new ModelCutBoundaryPlane[loop.Count];
        for (int i = 0; i < sides.Length; i++)
        {
            var point = loop[i];
            var edge = Difference(loop[(i + 1) % loop.Count], point);
            if (edge.Cross(axis).Unit() is not { } normal)
                return null;

            double centroidDistance = Difference(center, point).Dot(normal);
            if (centroidDistance > 0)
                normal = Negate(normal);
            // Every vertex of a convex loop lies in the inward half-space of each edge.
            if (!(Math.Abs(centroidDistance) > PlaneTolerance) ||
                loop.Any(vertex => Difference(vertex, point).Dot(normal) > PlaneTolerance))
                return null;

            sides[i] = new(point, normal);
        }

        return new(Array.AsReadOnly(sides), new(origin, Negate(axis)), new(end, axis));
    }

    internal static ModelCutPrismGeometry Read(ModelRectangularMemberGeometry tool)
    {
        var start = tool.StartCenter;
        var axis = tool.Axis;
        var width = tool.WidthAxis;
        var height = tool.HeightAxis;
        double halfWidth = tool.Section.Width / 2;
        double halfHeight = tool.Section.Height / 2;
        ModelCutBoundaryPlane[] sides =
        [
            new(Offset(start, width, -halfWidth), Negate(width)),
            new(Offset(start, width, halfWidth), width),
            new(Offset(start, height, -halfHeight), Negate(height)),
            new(Offset(start, height, halfHeight), height),
        ];
        return new(Array.AsReadOnly(sides), new(start, Negate(axis)), new(tool.EndCenter, axis));
    }

    internal static ModelTaperedCutPrismGeometry? Read(ModelTaperedSectionGeometry tool, ModelCutBoundaryPlane? contactPlane)
    {
        const double contactTolerance = 0.0001;
        const double directionTolerance = 1e-8;
        if (tool.StartContour is not { Count: 4 } start || tool.EndContour is not { Count: 4 } end ||
            !(Difference(tool.EndReference, tool.StartReference).Dot(tool.Axis) > 0))
            return null;

        var mouthPlane = contactPlane ?? new(tool.EndReference, tool.Axis);
        var axis = tool.Axis;
        double alignment = mouthPlane.Normal.Dot(axis);
        if (!(alignment > 1 - directionTolerance) ||
            !(Math.Abs(mouthPlane.Normal.Dot(mouthPlane.Normal) - 1) <= directionTolerance) ||
            !(Math.Abs(axis.Dot(axis) - 1) <= directionTolerance) ||
            start.Any(vertex => !(Math.Abs(Difference(vertex, tool.StartReference).Dot(axis)) <= PlaneTolerance)) ||
            end.Any(vertex => !(Math.Abs(Difference(vertex, tool.EndReference).Dot(axis)) <= PlaneTolerance)))
            return null;

        IReadOnlyList<ModelVector3D> mouth = end;
        if (contactPlane.HasValue)
        {
            var projected = new ModelVector3D[4];
            for (int i = 0; i < projected.Length; i++)
            {
                double travel = -Difference(end[i], mouthPlane.Origin).Dot(mouthPlane.Normal) / alignment;
                if (!(Math.Abs(travel) <= contactTolerance))
                    return null;
                projected[i] = Offset(end[i], axis, travel);
                if (!(Difference(projected[i], tool.StartReference).Dot(axis) > 0))
                    return null;
            }
            mouth = Array.AsReadOnly(projected);
        }

        var sides = new ModelCutBoundaryPlane[4];
        double sideTolerance = contactPlane.HasValue ? contactTolerance : PlaneTolerance;
        for (int i = 0; i < sides.Length; i++)
        {
            int next = (i + 1) % sides.Length;
            var a = start[i];
            var edge = Difference(start[next], a);
            if (edge.Cross(Difference(mouth[i], a)).Unit() is not { } normal ||
                !(Math.Abs(Difference(mouth[next], a).Dot(normal)) <= sideTolerance))
                return null;
            if (Difference(tool.StartReference, a).Dot(normal) > 0)
                normal = Negate(normal);
            sides[i] = new(a, normal);
        }

        return new(new(Array.AsReadOnly(sides), new(tool.StartReference, Negate(axis)), mouthPlane), mouth);
    }

    private static ModelVector3D Offset(ModelVector3D point, ModelVector3D axis, double distance) =>
        new(point.X + axis.X * distance, point.Y + axis.Y * distance, point.Z + axis.Z * distance);

    private static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static ModelVector3D Negate(ModelVector3D v) => new(-v.X, -v.Y, -v.Z);
}
