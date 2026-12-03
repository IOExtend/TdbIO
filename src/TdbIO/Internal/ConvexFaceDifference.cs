namespace TdbIO.Internal;

// Extracts the boundary of one convex face minus a union of convex sections.
internal static class ConvexFaceDifference
{
    internal const double Tolerance = 1e-7;
    private const double Grid = 1 / Tolerance;

    internal static List<FacePoint[]>? Read(FacePoint[] face, IReadOnlyList<FacePoint[]> tools)
    {
        var boundary = new HashSet<(Node Start, Node End)>();
        AddBoundary(face, -1);
        for (int i = 0; i < tools.Count; i++)
            AddBoundary(tools[i], i);

        var outgoing = new Dictionary<Node, Node>(boundary.Count);
        foreach (var (start, end) in boundary)
            if (!outgoing.TryAdd(start, end))
                return null;

        var loops = new List<FacePoint[]>();
        while (outgoing.Count > 0)
        {
            Node first = outgoing.First().Key;
            var loop = new List<FacePoint>();
            Node current = first;
            do
            {
                loop.Add(new(current.X / Grid, current.Y / Grid));
                if (!outgoing.Remove(current, out current))
                    return null;
            } while (current != first);

            var corners = new List<FacePoint>(loop.Count);
            for (int i = 0; i < loop.Count; i++)
            {
                var before = loop[(i + loop.Count - 1) % loop.Count];
                var after = loop[(i + 1) % loop.Count];
                if (Math.Abs(SignedDistance(before, after, loop[i])) > 2 * Tolerance)
                    corners.Add(loop[i]);
            }
            if (corners.Count < 3 || Math.Abs(TwiceArea(corners)) <= Tolerance * Tolerance)
                return null;
            loops.Add(corners.ToArray());
        }
        return loops;

        void AddBoundary(FacePoint[] polygon, int cutter)
        {
            for (int i = 0; i < polygon.Length; i++)
            {
                var start = polygon[i];
                var end = polygon[(i + 1) % polygon.Length];
                if (start == end) continue;
                var left = new Interval(0, 1);
                if (cutter >= 0)
                {
                    // A tool edge on the original perimeter belongs to the original face, if retained.
                    if (Clip(start, end, face, leftSide: true) is not { } insideLeft ||
                        Clip(start, end, face, leftSide: false) is not { } insideRight ||
                        Math.Max(insideLeft.Start, insideRight.Start) >= Math.Min(insideLeft.End, insideRight.End))
                        continue;
                    left = new(Math.Max(insideLeft.Start, insideRight.Start), Math.Min(insideLeft.End, insideRight.End));
                }

                var removed = new List<Interval>();
                for (int j = 0; j < tools.Count; j++)
                {
                    if (j == cutter) continue;
                    if (Clip(start, end, tools[j], leftSide: cutter < 0) is { } covered)
                        removed.Add(covered);
                    // Coincident edges of overlapping tools belong to the first tool.
                    if (j < cutter && Clip(start, end, tools[j], leftSide: true) is { } shared)
                        removed.Add(shared);
                }
                double position = left.Start;
                foreach (var interval in removed.OrderBy(interval => interval.Start))
                {
                    AddSegment(position, Math.Min(interval.Start, left.End));
                    position = Math.Max(position, interval.End);
                    if (position >= left.End) break;
                }
                AddSegment(position, left.End);

                void AddSegment(double from, double to)
                {
                    if (from >= to) return;
                    var a = Node.At(start, end, from);
                    var b = Node.At(start, end, to);
                    if (a != b)
                        boundary.Add(cutter < 0 ? (a, b) : (b, a));
                }
            }
        }
    }

    private static Interval? Clip(FacePoint start, FacePoint end, FacePoint[] polygon, bool leftSide)
    {
        double min = 0, max = 1;
        for (int i = 0; i < polygon.Length; i++)
        {
            FacePoint a = polygon[i], b = polygon[(i + 1) % polygon.Length];
            double first = SnapDistance(SignedDistance(a, b, start));
            double last = SnapDistance(SignedDistance(a, b, end));
            if (first == 0 && last == 0)
            {
                bool sameDirection = (b.X - a.X) * (end.X - start.X) + (b.Y - a.Y) * (end.Y - start.Y) > 0;
                if (sameDirection != leftSide) return null;
            }
            else if (first < 0)
            {
                if (last <= 0) return null;
                min = Math.Max(min, first / (first - last));
            }
            else if (last < 0)
            {
                max = Math.Min(max, first / (first - last));
            }
            if (min >= max) return null;
        }
        return new(min, max);
    }

    internal static bool Contains(IReadOnlyList<FacePoint> ring, FacePoint point)
    {
        bool inside = false;
        for (int i = 0; i < ring.Count; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % ring.Count];
            if (Math.Abs(SignedDistance(a, b, point)) <= Tolerance &&
                point.X >= Math.Min(a.X, b.X) - Tolerance && point.X <= Math.Max(a.X, b.X) + Tolerance &&
                point.Y >= Math.Min(a.Y, b.Y) - Tolerance && point.Y <= Math.Max(a.Y, b.Y) + Tolerance)
                return true;
            if ((a.Y > point.Y) != (b.Y > point.Y) &&
                point.X < a.X + (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y))
                inside = !inside;
        }
        return inside;
    }

    internal static double TwiceArea(IReadOnlyList<FacePoint> loop)
    {
        double area = 0;
        var origin = loop[0];
        for (int i = 1; i + 1 < loop.Count; i++)
            area += (loop[i].X - origin.X) * (loop[i + 1].Y - origin.Y) -
                (loop[i].Y - origin.Y) * (loop[i + 1].X - origin.X);
        return area;
    }

    internal static double SignedDistance(FacePoint a, FacePoint b, FacePoint point) =>
        ((b.X - a.X) * (point.Y - a.Y) - (b.Y - a.Y) * (point.X - a.X)) / double.Hypot(b.X - a.X, b.Y - a.Y);

    private static double SnapDistance(double distance) => Math.Abs(distance) <= Tolerance ? 0 : distance;

    private readonly record struct Interval(double Start, double End);

    private readonly record struct Node(long X, long Y)
    {
        internal static Node At(FacePoint start, FacePoint end, double fraction) => new(
            (long)Math.Round((start.X + (end.X - start.X) * fraction) * Grid),
            (long)Math.Round((start.Y + (end.Y - start.Y) * fraction) * Grid));
    }
}

internal readonly record struct FacePoint(double X, double Y);
