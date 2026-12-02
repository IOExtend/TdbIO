using IOScene;

namespace TdbIO.Scene;

internal static class PlateBoundaryTriangulation
{
    internal static int[]? Triangulate(Vector3d[] boundary, Vector3d normal, out int winding)
    {
        var points = Project(boundary, normal, boundary[0]);
        double area = TwiceArea(points);

        winding = 0;
        if (area == 0 || !double.IsFinite(area) || !IsSimple(points))
            return null;

        winding = Math.Sign(area);
        if (winding < 0) Array.Reverse(points);
        return ClipEars(points);
    }

    // Returns caps indexed into the outer boundary followed by each hole, all in their input order.
    internal static int[]? Triangulate(Vector2d[] outer, IReadOnlyList<Vector2d[]> holes,
        out int[] winding)
    {
        var rings = new[] { outer }.Concat(holes).ToArray();
        var projected = rings.SelectMany(ring => ring).ToArray();
        var boundary = new List<int>(outer.Length);
        var bridges = new List<(int Start, int End)>(holes.Count);
        var usedBridgeEnds = new HashSet<int>();
        var ringEdges = new List<(int Start, int End)>(projected.Length);
        winding = new int[rings.Length];
        double twiceArea = 0;
        int offset = 0;
        for (int ring = 0; ring < rings.Length; ring++)
        {
            var points = rings[ring];
            double area = TwiceArea(points);
            winding[ring] = Math.Sign(area);
            bool isOuter = ring == 0;
            twiceArea += isOuter ? Math.Abs(area) : -Math.Abs(area);
            if (isOuter)
            {
                var indices = Enumerable.Range(0, points.Length);
                boundary.AddRange(area > 0 ? indices : indices.Reverse());
            }
            for (int i = 0; i < points.Length; i++)
                ringEdges.Add((offset + i, offset + (i + 1) % points.Length));
            offset += points.Length;
        }

        offset = outer.Length;
        for (int ring = 1; ring < rings.Length; ring++)
        {
            Vector2d[] hole = rings[ring];
            int from = -1, to = -1;
            double best = double.PositiveInfinity;
            for (int i = 0; i < boundary.Count; i++)
            {
                int a = boundary[i];
                if (usedBridgeEnds.Contains(a)) continue;
                for (int b = offset; b < offset + hole.Length; b++)
                {
                    double dx = projected[b].X - projected[a].X, dy = projected[b].Y - projected[a].Y;
                    double length = dx * dx + dy * dy;
                    if (length >= best || !Visible(a, b)) continue;
                    best = length;
                    from = i;
                    to = b;
                }
            }
            if (from < 0) return null;

            // A bridge traversed in both directions connects this hole to the cap's boundary
            // without adding material. Side walls are still built from the original rings.
            int start = boundary[from];
            bridges.Add((start, to));
            usedBridgeEnds.Add(start);
            usedBridgeEnds.Add(to);
            int step = -winding[ring];
            var walk = Enumerable.Range(0, hole.Length)
                .Select(i => offset + (to - offset + step * i + hole.Length) % hole.Length);
            boundary.InsertRange(from + 1, walk.Append(to).Append(start));
            offset += hole.Length;
        }

        var bridged = boundary.Select(index => projected[index]).ToArray();
        if (ClipEars(bridged, hasBridges: true) is not { } triangles) return null;
        double meshArea = 0;
        for (int i = 0; i < triangles.Length; i += 3)
            meshArea += Turn(bridged[triangles[i]], bridged[triangles[i + 1]], bridged[triangles[i + 2]]);
        return Math.Abs(meshArea - twiceArea) <= twiceArea * 1e-10
            ? triangles.Select(index => boundary[index]).ToArray()
            : null;

        bool Visible(int a, int b)
        {
            Vector2d p = projected[a], q = projected[b];
            var midpoint = new Vector2d((p.X + q.X) / 2, (p.Y + q.Y) / 2);
            return Contains(outer, midpoint) && !holes.Any(ring => Contains(ring, midpoint))
                && !ringEdges.Any(Crosses) && !bridges.Any(Crosses);

            bool Crosses((int Start, int End) edge)
            {
                int c = edge.Start, d = edge.End;
                if (c == a || c == b || d == a || d == b)
                {
                    // Incident edges may meet at their endpoint, but a bridge cannot run along them.
                    int other = c == a || c == b ? d : c;
                    return Turn(p, q, projected[other]) == 0 && OnBox(p, q, projected[other]);
                }
                return Intersects(p, q, projected[c], projected[d]);
            }
        }
    }

    internal static bool HasUsableRing(Vector2d[] points)
    {
        double area = TwiceArea(points);
        return double.IsFinite(area) && area != 0 && IsSimple(points);
    }

    private static double TwiceArea(Vector2d[] points)
    {
        double area = 0;
        for (int i = 1; i + 1 < points.Length; i++)
            area += Turn(points[0], points[i], points[i + 1]);
        return area;
    }

    internal static bool Contains(Vector2d[] ring, Vector2d point)
    {
        int winding = 0;
        for (int i = 0; i < ring.Length; i++)
        {
            Vector2d a = ring[i], b = ring[(i + 1) % ring.Length];
            double turn = Turn(a, b, point);
            if (turn == 0 && OnBox(a, b, point)) return false;
            if (a.Y <= point.Y && b.Y > point.Y && turn > 0) winding++;
            if (a.Y > point.Y && b.Y <= point.Y && turn < 0) winding--;
        }
        return winding != 0;
    }

    internal static bool BoundariesMeet(Vector2d[] first, Vector2d[] second)
    {
        for (int i = 0; i < first.Length; i++)
        {
            for (int j = 0; j < second.Length; j++)
            {
                if (Intersects(first[i], first[(i + 1) % first.Length], second[j], second[(j + 1) % second.Length]))
                    return true;
            }
        }
        return false;
    }

    internal static Vector2d[] Project(Vector3d[] boundary, Vector3d normal, Vector3d origin)
    {
        double x = Math.Abs(normal.X);
        double y = Math.Abs(normal.Y);
        double z = Math.Abs(normal.Z);
        if (x >= y && x >= z)
            return boundary.Select(p => new Vector2d(p.Y - origin.Y, (p.Z - origin.Z) * Math.Sign(normal.X))).ToArray();
        if (y >= z)
            return boundary.Select(p => new Vector2d(p.Z - origin.Z, (p.X - origin.X) * Math.Sign(normal.Y))).ToArray();
        return boundary.Select(p => new Vector2d(p.X - origin.X, (p.Y - origin.Y) * Math.Sign(normal.Z))).ToArray();
    }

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

    private static int[]? ClipEars(Vector2d[] points, bool hasBridges = false)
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
        for (int i = 0; !hasBridges && i < count; i++)
            isEar[i] = IsEar(i);

        var triangles = new int[3 * (count - 2)];
        int end = 0;
        int start = 0;
        for (int remaining = count; remaining > 3; remaining--)
        {
            int ear = start;
            while (!(hasBridges ? IsEar(ear) : isEar[ear]))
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
            if (!hasBridges)
            {
                isEar[a] = IsEar(a);
                isEar[c] = IsEar(c);
            }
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
                if (hasBridges && (points[i] == points[a] || points[i] == points[b] || points[i] == points[c]))
                    continue;
                if ((hasBridges || Turn(points[previous[i]], points[i], points[next[i]]) <= 0) &&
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
