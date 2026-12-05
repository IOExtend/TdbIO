namespace TdbIO.Internal;

internal static class ReinforcementContourSectionReader
{
    private const double PlaneTolerance = 1e-6;

    internal static IReadOnlyList<ReinforcementContourSectionSegment>? Read(
        ModelReinforcementSubtype9Definition definition, double fraction)
    {
        if (fraction is not (>= 0 and <= 1))
            throw new ArgumentOutOfRangeException(nameof(fraction), fraction, "The contour section position must be between zero and one.");
        if (definition.Elements8.Count == 0 ||
            definition.Elements12 is not [{ Points: [var first, var last] }] ||
            !IsStraightVertex(first) || !IsStraightVertex(last) ||
            Difference(last.Position, first.Position).Unit() is not { } axis)
            return null;

        var origin = Interpolate(first.Position, last.Position, fraction);
        var result = new List<ReinforcementContourSectionSegment>();
        Span<ModelVector3D> vertices = stackalloc ModelVector3D[4];
        Span<ModelVector3D> intersections = stackalloc ModelVector3D[4];
        foreach (var element in definition.Elements8)
        {
            if (!TryReadQuadrilateral(element.Points, vertices) ||
                !TryIntersect(vertices, origin, axis, intersections, out int count))
                return null;
            if (count == 2)
                result.Add(new ReinforcementContourSectionSegment(element.Id, intersections[0], intersections[1]));
        }
        return result.AsReadOnly();
    }

    internal static bool TryReadQuadrilateral(IReadOnlyList<GeometryListPoint>? points, Span<ModelVector3D> vertices)
    {
        if (points is not { Count: 4 }) return false;
        for (int i = 0; i < vertices.Length; i++)
        {
            if (!IsStraightVertex(points[i])) return false;
            vertices[i] = points[i].Position;
        }
        var ab = Difference(vertices[1], vertices[0]);
        var ad = Difference(vertices[3], vertices[0]);
        if (ab.Cross(ad).Unit() is not { } normal ||
            !(Math.Abs(Difference(vertices[2], vertices[0]).Dot(normal)) <= PlaneTolerance))
            return false;

        for (int i = 0; i < vertices.Length; i++)
        {
            var a = vertices[i];
            var b = vertices[(i + 1) % vertices.Length];
            var c = vertices[(i + 2) % vertices.Length];
            double turn = Difference(b, a).Cross(Difference(c, b)).Dot(normal);
            if (!(turn > 0) || !double.IsFinite(turn)) return false;
        }
        return true;
    }

    private static bool TryIntersect(ReadOnlySpan<ModelVector3D> vertices, ModelVector3D origin, ModelVector3D axis,
        Span<ModelVector3D> intersections, out int count)
    {
        count = 0;
        Span<double> distances = stackalloc double[4];
        bool coplanar = true;
        for (int i = 0; i < vertices.Length; i++)
        {
            double distance = Difference(vertices[i], origin).Dot(axis);
            if (!double.IsFinite(distance)) return false;
            distances[i] = Math.Abs(distance) <= PlaneTolerance ? 0 : distance;
            coplanar &= distances[i] == 0;
        }
        if (coplanar) return false;

        for (int i = 0; i < vertices.Length; i++)
        {
            int next = (i + 1) % vertices.Length;
            double from = distances[i], to = distances[next];
            if (from == 0)
                intersections[count++] = vertices[i];
            else if (to != 0 && Math.Sign(from) != Math.Sign(to))
            {
                double difference = from - to;
                if (!double.IsFinite(difference)) return false;
                intersections[count++] = Interpolate(vertices[i], vertices[next], from / difference);
            }
        }
        return count <= 2;
    }

    internal static bool IsStraightVertex(GeometryListPoint point) => point.Code == 0 && point.Parameters == default;

    private static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static ModelVector3D Interpolate(ModelVector3D a, ModelVector3D b, double fraction) =>
        new((1 - fraction) * a.X + fraction * b.X, (1 - fraction) * a.Y + fraction * b.Y,
            (1 - fraction) * a.Z + fraction * b.Z);
}
