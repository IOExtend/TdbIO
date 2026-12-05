using IOScene;

namespace TdbIO.Scene;

internal static class SectionOutline
{
    internal static void AddQuarterArc(List<Vector2d> points, double x, double y, double radius,
        int dx, int dy, int turn)
    {
        AddDistinct(points, new(x + radius * dx, y + radius * dy));
        if (radius == 0)
            return;

        const int steps = 18;
        for (int step = 1; step < steps; step++)
        {
            var (sin, cos) = Math.SinCos(turn * step * (Math.PI / 2) / steps);
            points.Add(new(x + radius * (dx * cos - dy * sin), y + radius * (dy * cos + dx * sin)));
        }
        AddDistinct(points, new(x - radius * dy * turn, y + radius * dx * turn));
    }

    internal static void AddDistinct(List<Vector2d> points, Vector2d point)
    {
        if (points.Count == 0 || !points[^1].Equals(point))
            points.Add(point);
    }
}
