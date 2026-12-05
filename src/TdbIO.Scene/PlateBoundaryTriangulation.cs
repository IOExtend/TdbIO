using IOScene;

namespace TdbIO.Scene;

internal static class PlateBoundaryTriangulation
{
    internal static int[]? Triangulate(Vector3d[] boundary, Vector3d normal, out int winding)
    {
        var points = Project(boundary, normal);
        double area = 0;
        for (int i = 1; i + 1 < points.Length; i++)
            area += Turn(points[0], points[i], points[i + 1]);

        winding = 0;
        if (area == 0 || !double.IsFinite(area) || !IsSimple(points))
            return null;

        winding = Math.Sign(area);
        if (winding < 0) Array.Reverse(points);
        return ClipEars(points);
    }

    internal static Vector2d[] Project(Vector3d[] boundary, Vector3d normal)
    {
        double x = Math.Abs(normal.X);
        double y = Math.Abs(normal.Y);
        double z = Math.Abs(normal.Z);
        var origin = boundary[0];
        if (x >= y && x >= z)
            return boundary.Select(p => new Vector2d(p.Y - origin.Y, (p.Z - origin.Z) * Math.Sign(normal.X))).ToArray();
        if (y >= z)
            return boundary.Select(p => new Vector2d(p.Z - origin.Z, (p.X - origin.X) * Math.Sign(normal.Y))).ToArray();
        return boundary.Select(p => new Vector2d(p.X - origin.X, (p.Y - origin.Y) * Math.Sign(normal.Z))).ToArray();
    }

    internal static bool HasUsableRing(Vector2d[] points) => points.Length >= 3 && IsSimple(points);

    private static bool IsSimple(Vector2d[] points)
    {
        if (points.Distinct().Count() != points.Length) return false;
        for (int a = 0; a < points.Length; a++)
        {
            int b = (a + 1) % points.Length;
            for (int c = a + 2; c < points.Length; c++)
            {
                int d = (c + 1) % points.Length;
                if (d != a && Intersects(points[a], points[b], points[c], points[d]))
                    return false;
            }
        }
        return true;
    }

    private static bool Intersects(Vector2d a, Vector2d b, Vector2d c, Vector2d d)
    {
        double abc = Turn(a, b, c), abd = Turn(a, b, d);
        double cda = Turn(c, d, a), cdb = Turn(c, d, b);
        return (Opposite(abc, abd) && Opposite(cda, cdb))
            || (abc == 0 && OnBox(a, b, c)) || (abd == 0 && OnBox(a, b, d))
            || (cda == 0 && OnBox(c, d, a)) || (cdb == 0 && OnBox(c, d, b));
    }

    private static bool Opposite(double a, double b) => (a < 0 && b > 0) || (a > 0 && b < 0);

    private static bool OnBox(Vector2d a, Vector2d b, Vector2d p) =>
        p.X >= Math.Min(a.X, b.X) && p.X <= Math.Max(a.X, b.X) &&
        p.Y >= Math.Min(a.Y, b.Y) && p.Y <= Math.Max(a.Y, b.Y);

    private static int[]? ClipEars(Vector2d[] points)
    {
        int count = points.Length;
        var next = new int[count];
        var previous = new int[count];
        var isEar = new bool[count];
        for (int i = 0; i < count; i++)
        {
            next[i] = (i + 1) % count;
            previous[i] = (i + count - 1) % count;
        }
        for (int i = 0; i < count; i++)
            isEar[i] = IsEar(i);

        var triangles = new int[3 * (count - 2)];
        int end = 0;
        int start = 0;
        for (int remaining = count; remaining > 3; remaining--)
        {
            int ear = start;
            while (!isEar[ear])
            {
                ear = next[ear];
                if (ear == start) return null;
            }

            int a = previous[ear];
            int c = next[ear];
            Add(a, ear, c);
            next[a] = c;
            previous[c] = a;
            start = c;
            // Only these vertices acquire new neighbors when a convex vertex is clipped.
            isEar[a] = IsEar(a);
            isEar[c] = IsEar(c);
        }

        int second = next[start];
        int third = next[second];
        if (!(Turn(points[start], points[second], points[third]) > 0))
            return null;
        Add(start, second, third);
        return triangles;

        bool IsEar(int b)
        {
            int a = previous[b], c = next[b];
            if (!(Turn(points[a], points[b], points[c]) > 0)) return false;
            for (int i = next[c]; i != a; i = next[i])
            {
                // Only reflex or collinear vertices can lie inside this triangle or on its diagonal.
                if (Turn(points[previous[i]], points[i], points[next[i]]) <= 0 &&
                    Turn(points[a], points[b], points[i]) >= 0 &&
                    Turn(points[b], points[c], points[i]) >= 0 &&
                    Turn(points[c], points[a], points[i]) >= 0)
                    return false;
            }
            return true;
        }

        void Add(int a, int b, int c)
        {
            triangles[end++] = a;
            triangles[end++] = b;
            triangles[end++] = c;
        }
    }

    private static double Turn(Vector2d a, Vector2d b, Vector2d c) =>
        (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
}
