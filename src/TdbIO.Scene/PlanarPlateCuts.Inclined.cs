using Clipper2Lib;
using IOScene;
using static TdbIO.Scene.PolygonCapTriangulation;

namespace TdbIO.Scene;

internal static partial class PlanarPlateCuts
{
    // The two sections can differ by a fraction of the regular clipping grid.
    private const double InclinedGridUnitsPerMetre = 100_000_000_000;

    private static bool TryCreateInclined(int id, PlatePlane plane, Vector3d[] top,
        IReadOnlyList<Footprint> footprints, out SceneGeometry? mesh)
    {
        mesh = null;
        const double scale = InclinedGridUnitsPerMetre;
        if (plane.Project(top, scale) is not { } subject) return false;
        var fixedTools = new Paths64();
        var moving = new List<MovingRing>();
        foreach (var footprint in footprints)
        {
            if (plane.Project(footprint.Top, scale) is not { } path) return false;
            if (footprint.Shift is not { } shift)
            {
                fixedTools.Add(path);
                continue;
            }
            if (plane.ProjectVector(shift, scale) is not { } offset) return false;
            path = Clipper.TrimCollinear(path);
            if (path.Count < 3) return false;
            moving.Add(new(path, offset));
        }
        if (moving.Count == 0 || Subtract([Clipper.TrimCollinear(subject)], fixedTools) is not { } stationary)
            return false;
        if (stationary.Count == 0) return true;

        var stationaryEdges = stationary.SelectMany(path => Edges(path, default)).ToArray();
        var sources = new List<SourceEdge>(stationaryEdges);
        var swept = new List<GridBounds>();
        var movingTop = new Paths64();
        var movingBottom = new Paths64();
        foreach (var ring in moving)
        {
            GridBounds bounds = GridBounds.Of(ring.Top, ring.Offset);
            if (swept.Any(bounds.Meets)) return false;
            swept.Add(bounds);
            SourceEdge[] edges = Edges(ring.Top, ring.Offset).ToArray();
            if (edges.Any(edge => stationaryEdges.Any(other => CanChangeCrossing(edge, other))))
                return false;
            sources.AddRange(edges);
            movingTop.Add(ring.Top);
            movingBottom.Add(new Path64(ring.Top.Select(point => point + ring.Offset)));
        }

        if (Subtract(stationary, movingTop) is not { } upper ||
            Subtract(stationary, movingBottom) is not { } lower)
            return false;
        if (upper.Count == 0 || lower.Count == 0) return upper.Count == lower.Count;
        Int128 upperArea = TwiceArea(upper), lowerArea = TwiceArea(lower), fixedArea = TwiceArea(stationary);
        if (upperArea <= 0 || lowerArea <= 0 || upperArea > fixedArea || lowerArea > fixedArea ||
            (upperArea == fixedArea && lowerArea == fixedArea))
            return false;

        if (MatchBoundaries(upper, lower, sources) is not { } lowerByUpper ||
            TriangulateCap(upper, upperArea) is not { } upperIndices ||
            TriangulateCap(lower, lowerArea) is not { } lowerIndices)
            return false;

        Vector3d[] upperFace = upper.SelectMany(path => path).Select(p => plane.Lift(p, scale)).ToArray();
        Vector3d[] lowerVertices = lower.SelectMany(path => path)
            .Select(p => plane.Lift(p, scale) + plane.Normal * plane.BottomDepth).ToArray();
        var upperByLower = new int[lowerByUpper.Length];
        for (int i = 0; i < lowerByUpper.Length; i++)
            upperByLower[lowerByUpper[i]] = i;
        mesh = ExtrusionMesh.Assemble(id, upperFace, lowerByUpper.Select(i => lowerVertices[i]).ToArray(),
            plane.Normal, upper.Select(path => path.Count).ToArray(), upperIndices,
            lowerIndices.Select(i => upperByLower[i]).ToArray());
        return mesh is not null;
    }

    private sealed record MovingRing(Path64 Top, Point64 Offset);

    private readonly record struct SourceEdge(Point64 Start, Point64 End, Point64 Offset);

    private static IEnumerable<SourceEdge> Edges(Path64 path, Point64 offset)
    {
        for (int i = 0; i < path.Count; i++)
            yield return new(path[i], path[(i + 1) % path.Count], offset);
    }

    private static bool CanChangeCrossing(SourceEdge moving, SourceEdge fixedEdge)
    {
        // A moving intersection can enter or leave a segment only at an endpoint.
        // In the moving edge's frame, the fixed endpoints move by the opposite offset.
        var backwards = new Point64(-moving.Offset.X, -moving.Offset.Y);
        return CouldReachEdge(moving.Start, moving.Offset, fixedEdge.Start, fixedEdge.End) ||
            CouldReachEdge(moving.End, moving.Offset, fixedEdge.Start, fixedEdge.End) ||
            CouldReachEdge(fixedEdge.Start, backwards, moving.Start, moving.End) ||
            CouldReachEdge(fixedEdge.End, backwards, moving.Start, moving.End);
    }

    private static bool CouldReachEdge(Point64 start, Point64 shift, Point64 a, Point64 b)
    {
        Point64 d = b - a, p = start - a, q = p + shift;
        Int128 side0 = Cross(d, p), side1 = Cross(d, q);
        // A zero cannot occur when both distances from the supporting line have the same nonzero sign.
        if (side0 != 0 && Int128.Sign(side0) == Int128.Sign(side1)) return false;
        Int128 end = Dot(d, d), along0 = Dot(d, p), along1 = Dot(d, q);
        // If the point reaches the supporting line, its projection lies between these bounds.
        // Bounds outside the segment certify that no endpoint is crossed.
        return Int128.Max(along0, along1) >= 0 && Int128.Min(along0, along1) <= end;
    }

    private static int[]? MatchBoundaries(Paths64 upper, Paths64 lower, IReadOnlyList<SourceEdge> sources)
    {
        int upperCount = upper.Sum(path => path.Count), lowerCount = lower.Sum(path => path.Count);
        if (upperCount != lowerCount || LabelEdges(upper, sources, false) is not { } top ||
            LabelEdges(lower, sources, true) is not { } bottom)
            return null;
        int[] correspondence = new int[upperCount], reverse = new int[lowerCount];
        Array.Fill(correspondence, -1);
        Array.Fill(reverse, -1);
        for (int label = 0; label < sources.Count; label++)
        {
            var first = top.GetValueOrDefault(label);
            var second = bottom.GetValueOrDefault(label);
            if ((first?.Count ?? 0) != (second?.Count ?? 0)) return null;
            if (first is null || second is null) continue;
            first.Sort((a, b) => a.Order.CompareTo(b.Order));
            second.Sort((a, b) => a.Order.CompareTo(b.Order));
            for (int i = 0; i < first.Count; i++)
            {
                var a = first[i];
                var b = second[i];
                if (a.Forward != b.Forward || !Pair(a.Start, b.Start) || !Pair(a.End, b.End))
                    return null;
            }
        }
        return correspondence.All(i => i >= 0) ? correspondence : null;

        bool Pair(int a, int b)
        {
            if ((correspondence[a] != -1 && correspondence[a] != b) || (reverse[b] != -1 && reverse[b] != a))
                return false;
            correspondence[a] = b;
            reverse[b] = a;
            return true;
        }
    }

    private readonly record struct CapEdge(int Start, int End, long Order, bool Forward);

    private static Dictionary<int, List<CapEdge>>? LabelEdges(Paths64 rings, IReadOnlyList<SourceEdge> sources, bool lower)
    {
        var labels = new Dictionary<int, List<CapEdge>>();
        int offset = 0;
        foreach (var ring in rings)
        {
            for (int i = 0; i < ring.Count; i++)
            {
                int next = (i + 1) % ring.Count;
                Point64 a = ring[i], b = ring[next];
                int label = -1;
                for (int j = 0; j < sources.Count; j++)
                {
                    var source = sources[j];
                    Point64 shift = lower ? source.Offset : default;
                    if (!OnSegment(a - shift, source) || !OnSegment(b - shift, source)) continue;
                    if (label >= 0) return null;
                    label = j;
                }
                if (label < 0) return null;
                Point64 d = sources[label].End - sources[label].Start;
                bool useX = Math.Abs(d.X) >= Math.Abs(d.Y);
                long start = useX ? a.X : a.Y, end = useX ? b.X : b.Y;
                if (start == end) return null;
                if (!labels.TryGetValue(label, out var edges))
                    labels.Add(label, edges = []);
                edges.Add(new(offset + i, offset + next, Math.Min(start, end), end > start));
            }
            offset += ring.Count;
        }
        return labels;
    }

    private static bool OnSegment(Point64 point, SourceEdge edge)
    {
        // Each clipped coordinate can be rounded by a grid unit.
        const int tolerance = 2;
        Point64 a = edge.Start, b = edge.End, d = b - a;
        return point.X >= Math.Min(a.X, b.X) - tolerance && point.X <= Math.Max(a.X, b.X) + tolerance &&
            point.Y >= Math.Min(a.Y, b.Y) - tolerance && point.Y <= Math.Max(a.Y, b.Y) + tolerance &&
            Int128.Abs(Cross(d, point - a)) <= (Int128)tolerance * (Math.Abs(d.X) + Math.Abs(d.Y));
    }

    private static Int128 Cross(Point64 a, Point64 b) => (Int128)a.X * b.Y - (Int128)a.Y * b.X;

    private static Int128 Dot(Point64 a, Point64 b) => (Int128)a.X * b.X + (Int128)a.Y * b.Y;

    private readonly record struct GridBounds(long MinX, long MinY, long MaxX, long MaxY)
    {
        internal static GridBounds Of(Path64 path, Point64 shift) => new(
            path.Min(p => p.X) + Math.Min(shift.X, 0), path.Min(p => p.Y) + Math.Min(shift.Y, 0),
            path.Max(p => p.X) + Math.Max(shift.X, 0), path.Max(p => p.Y) + Math.Max(shift.Y, 0));

        internal bool Meets(GridBounds other) =>
            MinX <= other.MaxX && MaxX >= other.MinX && MinY <= other.MaxY && MaxY >= other.MinY;
    }
}
