namespace TdbIO.Internal;

internal static class CutPrismReader
{
    private const double PlaneTolerance = 1e-6;

    internal static ModelCutPrismGeometry? Read(ModelPlateGeometry tool)
    {
        if (tool.Arcs.Count != 0 || tool.NegativeFace.Count < 3)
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

    private static ModelVector3D Offset(ModelVector3D point, ModelVector3D axis, double distance) =>
        new(point.X + axis.X * distance, point.Y + axis.Y * distance, point.Z + axis.Z * distance);

    private static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static ModelVector3D Negate(ModelVector3D v) => new(-v.X, -v.Y, -v.Z);
}
