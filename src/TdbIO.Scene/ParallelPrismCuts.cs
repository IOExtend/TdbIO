using Clipper2Lib;
using IOScene;
using static TdbIO.Scene.PolygonCapTriangulation;

namespace TdbIO.Scene;

internal static class ParallelPrismCuts
{
    private const double GridUnitsPerMetre = 100_000_000;
    private const double MaxGridCoordinate = 1e13;
    private const double HeightTolerance = 1e-8;

    internal static bool TryApply(SceneGeometry source, IReadOnlyList<ModelPartGeometryOperation> operations,
        ProfileCatalogDocument? catalog, out SceneGeometry? result)
    {
        result = null;
        if (operations.Count == 0)
            return false;

        double bottom = source.Vertices.Min(p => p.Z), top = source.Vertices.Max(p => p.Z);
        var grid = new HorizontalGrid(source.Vertices[0]);
        var tools = new Paths64();
        double lower = bottom, upper = top;
        foreach (var operation in operations)
        {
            if (!operation.IsCut || operation.Operand.GetCenteredPlateGeometry(catalog) is not { } cutter ||
                Math.Abs(cutter.Normal.X) > 1e-10 || Math.Abs(cutter.Normal.Y) > 1e-10)
                continue;
            double a = cutter.NegativeFace[0].Z * SectionExtrusionFrame.MetresPerMillimetre;
            double b = cutter.PositiveFace[0].Z * SectionExtrusionFrame.MetresPerMillimetre;
            double low = Math.Max(Math.Min(a, b), bottom), high = Math.Min(Math.Max(a, b), top);
            if (high - low <= HeightTolerance)
                continue;
            if (low - bottom <= HeightTolerance) low = bottom;
            if (top - high <= HeightTolerance) high = top;
            var normal = new Vector3d(cutter.Normal.X, cutter.Normal.Y, cutter.Normal.Z);
            var boundary = CenteredPlateMesh.SampleBoundary(cutter.PositiveFace, cutter.Arcs, normal, cutter.Thickness / 2);
            if (grid.Project(boundary) is not { } path)
                continue;
            if (tools.Count != 0 && (Math.Abs(low - lower) > HeightTolerance || Math.Abs(high - upper) > HeightTolerance))
                return false;
            tools.Add(path);
            lower = low;
            upper = high;
        }

        if (tools.Count == 0 || grid.ReadPrismOutline(source, bottom, top) is not { } outline ||
            Clip(outline, tools, ClipType.Intersection) is not { Count: > 0 } inside ||
            Clip(outline, tools, ClipType.Difference) is not { } outside)
            return false;

        // Give both regions identical subdivisions along shared boundaries, even if clipping
        // retained a collinear vertex in only one region.
        Point64[] nodes = inside.Concat(outside).SelectMany(path => path).Distinct().ToArray();
        Edge[] cut = Subdivide(inside, nodes).ToArray();
        Edge[] retained = Subdivide(outside, nodes).ToArray();
        var perimeter = new HashSet<Edge>(retained);
        foreach (Edge edge in cut)
        {
            if (!perimeter.Remove(edge.Reverse) && !perimeter.Add(edge))
                return false;
        }

        var mesh = new LayerMesh(grid);
        bool below = lower > bottom, above = upper < top;
        if (below) mesh.Walls(perimeter, bottom, lower);
        mesh.Walls(retained, lower, upper);
        if (above) mesh.Walls(perimeter, upper, top);
        if (!mesh.Cap(retained, bottom, up: false) || !mesh.Cap(retained, top, up: true) ||
            (below && (!mesh.Cap(cut, bottom, up: false) || !mesh.Cap(cut, lower, up: true))) ||
            (above && (!mesh.Cap(cut, upper, up: false) || !mesh.Cap(cut, top, up: true))) ||
            !mesh.HasPairedEdges())
            return false;

        result = mesh.Build(source.Id);
        return true;
    }

    private static Paths64? Clip(Paths64 outline, Paths64 tools, ClipType type)
    {
        var clipper = new Clipper64 { PreserveCollinear = true };
        clipper.AddSubject(outline);
        clipper.AddClip(tools);
        var result = new Paths64();
        return clipper.Execute(type, FillRule.NonZero, result) ? result : null;
    }

    private static IEnumerable<Edge> Subdivide(Paths64 paths, IReadOnlyList<Point64> nodes)
    {
        foreach (var path in paths)
        {
            for (int i = 0; i < path.Count; i++)
            {
                Point64 a = path[i], b = path[(i + 1) % path.Count], direction = b - a;
                Int128 length = Dot(direction, direction);
                var between = new List<(Point64 Point, Int128 Distance)>();
                foreach (Point64 p in nodes)
                {
                    Point64 offset = p - a;
                    Int128 distance = Dot(direction, offset);
                    if (distance > 0 && distance < length && Cross(direction, offset) == 0)
                        between.Add((p, distance));
                }
                Point64 previous = a;
                foreach (var split in between.OrderBy(p => p.Distance))
                {
                    yield return new(previous, split.Point);
                    previous = split.Point;
                }
                yield return new(previous, b);
            }
        }
    }

    private static Int128 Dot(Point64 a, Point64 b) => (Int128)a.X * b.X + (Int128)a.Y * b.Y;
    private static Int128 Cross(Point64 a, Point64 b) => (Int128)a.X * b.Y - (Int128)a.Y * b.X;

    private readonly record struct Edge(Point64 Start, Point64 End)
    {
        internal Edge Reverse => new(End, Start);
    }

    private readonly record struct HorizontalGrid(Vector3d Origin)
    {
        internal Vector3d Point(Point64 point, double height) =>
            new(Origin.X + point.X / GridUnitsPerMetre, Origin.Y + point.Y / GridUnitsPerMetre, height);

        internal Path64? Project(IReadOnlyList<Vector3d> boundary)
        {
            var path = new Path64(boundary.Count);
            foreach (Vector3d point in boundary)
            {
                if (ProjectPoint(point) is not { } p) return null;
                // Adjacent endpoints can coincide after projection onto the clipping grid.
                if (path.Count == 0 || path[^1] != p) path.Add(p);
            }
            if (path.Count > 1 && path[0] == path[^1]) path.RemoveAt(path.Count - 1);
            if (!PlateBoundaryTriangulation.HasUsableRing(path.Select(p => new Vector2d(p.X, p.Y)).ToArray()))
                return null;
            Int128 area = TwiceArea(path);
            if (area == 0) return null;
            if (area < 0) path.Reverse();
            return path;
        }

        internal Paths64? ReadPrismOutline(SceneGeometry source, double bottom, double top)
        {
            if (!(top - bottom > HeightTolerance))
                return null;
            var points = new Point64[source.Vertices.Count];
            var onTop = new bool[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                Vector3d vertex = source.Vertices[i];
                if (ProjectPoint(vertex) is not { } p) return null;
                bool upper = Math.Abs(vertex.Z - top) <= HeightTolerance;
                if (!upper && Math.Abs(vertex.Z - bottom) > HeightTolerance) return null;
                points[i] = p;
                onTop[i] = upper;
            }

            var lower = new HashSet<Edge>();
            var upperEdges = new HashSet<Edge>();
            for (int i = 0; i < source.Indices.Count; i += 3)
            {
                int a = source.Indices[i], b = source.Indices[i + 1], c = source.Indices[i + 2];
                Point64 p = points[a], q = points[b], r = points[c];
                Int128 area = Cross(q - p, r - p);
                if (onTop[a] != onTop[b] || onTop[a] != onTop[c])
                {
                    if (area != 0) return null;
                    continue;
                }
                bool topFace = onTop[a];
                if (topFace ? area <= 0 : area >= 0) return null;
                var edges = topFace ? upperEdges : lower;
                if (!topFace) (q, r) = (r, q);
                if (!AddEdge(edges, new(p, q)) || !AddEdge(edges, new(q, r)) || !AddEdge(edges, new(r, p)))
                    return null;
            }
            if (upperEdges.Count == 0 || !upperEdges.SetEquals(lower)) return null;

            var next = new Dictionary<Point64, Point64>();
            foreach (var edge in upperEdges)
                if (!next.TryAdd(edge.Start, edge.End)) return null;
            var paths = new Paths64();
            while (next.Count > 0)
            {
                Point64 first = next.First().Key;
                var path = new Path64();
                Point64 current = first;
                do
                {
                    path.Add(current);
                    if (!next.Remove(current, out current)) return null;
                } while (current != first);
                if (path.Count < 3) return null;
                paths.Add(path);
            }
            return paths;

            static bool AddEdge(HashSet<Edge> edges, Edge edge) => edges.Remove(edge.Reverse) || edges.Add(edge);
        }

        private Point64? ProjectPoint(Vector3d point)
        {
            double x = (point.X - Origin.X) * GridUnitsPerMetre;
            double y = (point.Y - Origin.Y) * GridUnitsPerMetre;
            return Math.Abs(x) <= MaxGridCoordinate && Math.Abs(y) <= MaxGridCoordinate
                ? new((long)Math.Round(x), (long)Math.Round(y)) : null;
        }
    }

    private sealed class LayerMesh(HorizontalGrid grid)
    {
        private readonly List<Vector3d> vertices = [];
        private readonly List<Vector3d> normals = [];
        private readonly List<int> indices = [];

        internal void Walls(IEnumerable<Edge> edges, double lower, double upper)
        {
            foreach (Edge edge in edges)
            {
                Vector3d a = grid.Point(edge.Start, lower), b = grid.Point(edge.End, lower);
                Vector3d c = grid.Point(edge.End, upper), d = grid.Point(edge.Start, upper);
                Vector3d normal = Vector3d.Cross(b - a, Vector3d.UnitZ).Normalized();
                int first = vertices.Count;
                vertices.AddRange([a, b, c, d]);
                normals.AddRange([normal, normal, normal, normal]);
                indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
            }
        }

        internal bool Cap(IEnumerable<Edge> edges, double height, bool up)
        {
            var points = new List<Vector3d>();
            var ids = new Dictionary<Point64, int>();
            var boundary = new List<(int, int)>();
            foreach (Edge edge in edges)
            {
                int a = PointId(edge.Start), b = PointId(edge.End);
                // The cap builder takes the exposed edges of the adjoining walls.
                boundary.Add(up ? (b, a) : (a, b));
            }
            return PlaneCutCap.Append(points, up ? Vector3d.UnitZ : -Vector3d.UnitZ, boundary,
                vertices, normals, indices);

            int PointId(Point64 p)
            {
                if (ids.TryGetValue(p, out int id)) return id;
                id = points.Count;
                points.Add(grid.Point(p, height));
                ids.Add(p, id);
                return id;
            }
        }

        internal bool HasPairedEdges()
        {
            var edges = new HashSet<(Vector3d Start, Vector3d End)>();
            for (int i = 0; i < indices.Count; i += 3)
            {
                Vector3d a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]];
                if (a == b || b == c || c == a || !edges.Add((a, b)) || !edges.Add((b, c)) || !edges.Add((c, a)))
                    return false;
            }
            return edges.All(edge => edges.Contains((edge.End, edge.Start)));
        }

        internal SceneGeometry? Build(int id) => indices.Count == 0 ? null : new SceneGeometry
        {
            Id = id,
            Topology = SceneTopology.Triangles,
            Vertices = vertices,
            Normals = normals,
            Indices = indices,
        };
    }
}
