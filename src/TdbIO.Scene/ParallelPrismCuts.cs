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
        ProfileCatalogDocument? catalog, out SceneGeometry? result, bool throughCutsApplied = false,
        bool partialDepthOnly = false)
    {
        result = null;
        if (operations.Count == 0)
            return false;

        double bottom = source.Vertices.Min(p => p.Z), top = source.Vertices.Max(p => p.Z);
        var grid = new HorizontalGrid(source.Vertices[0]);
        var tools = new List<Tool>();
        foreach (var operation in operations)
        {
            if (operation.ResolveContourCutGeometry(catalog) is not { } cutter ||
                Math.Abs(cutter.Normal.X) > 1e-10 || Math.Abs(cutter.Normal.Y) > 1e-10)
                continue;
            double a = cutter.NegativeFace[0].Z * SectionExtrusionFrame.MetresPerMillimetre;
            double b = cutter.PositiveFace[0].Z * SectionExtrusionFrame.MetresPerMillimetre;
            if (throughCutsApplied && cutter.Arcs.Count == 0 &&
                Math.Min(a, b) < bottom - HeightTolerance && Math.Max(a, b) > top + HeightTolerance)
                continue;
            double low = Math.Max(Math.Min(a, b), bottom), high = Math.Min(Math.Max(a, b), top);
            if (high - low <= HeightTolerance)
                continue;
            if (low - bottom <= HeightTolerance) low = bottom;
            if (top - high <= HeightTolerance) high = top;
            if (partialDepthOnly && low == bottom && high == top) continue;
            var normal = new Vector3d(cutter.Normal.X, cutter.Normal.Y, cutter.Normal.Z);
            var boundary = CenteredPlateMesh.SampleBoundary(cutter.PositiveFace, cutter.Arcs, normal, cutter.Thickness / 2);
            if (grid.Project(boundary) is not { } path)
                continue;
            tools.Add(new(path, low, high));
        }

        return TryBuildLayers(source, grid, tools, bottom, top, out result);
    }

    internal static bool TryApplyISection(SceneGeometry source, ModelISectionMemberGeometry section,
        out SceneGeometry? result)
    {
        result = null;
        const double metres = SectionExtrusionFrame.MetresPerMillimetre;
        var origin = Vector(section.StartCenter) * metres;
        var width = Vector(section.WidthAxis);
        var height = Vector(section.HeightAxis);
        var axis = Vector(section.Axis);
        var local = new SceneGeometry
        {
            Id = source.Id,
            Topology = source.Topology,
            Vertices = source.Vertices.Select(ToLocal).ToArray(),
            Indices = source.Indices,
        };
        double bottom = local.Vertices.Min(p => p.Z), top = local.Vertices.Max(p => p.Z);
        double end = ToLocal(Vector(section.EndCenter) * metres).Z;
        double lower = Math.Max(0, bottom), upper = Math.Min(end, top);
        if (!(upper - lower > HeightTolerance)) return false;
        if (lower - bottom <= HeightTolerance) lower = bottom;
        if (top - upper <= HeightTolerance) upper = top;
        var grid = new HorizontalGrid(local.Vertices[0]);
        var outline = CatalogISectionMesh.Outline(section.Section)
            .Select(point => new Vector3d(point.X * metres, point.Y * metres, 0)).ToArray();
        if (grid.Project(outline) is not { } footprint ||
            !TryBuildLayers(local, grid, [new(footprint, lower, upper)], bottom, top, out var cut))
            return false;
        if (cut is not null)
        {
            cut.Vertices = cut.Vertices.Select(point => origin + ToWorldVector(point)).ToArray();
            cut.Normals = cut.Normals?.Select(ToWorldVector).ToArray();
        }
        result = cut;
        return true;

        Vector3d ToLocal(Vector3d point)
        {
            var relative = point - origin;
            return new(Vector3d.Dot(relative, width), Vector3d.Dot(relative, height), Vector3d.Dot(relative, axis));
        }

        Vector3d ToWorldVector(Vector3d point) => width * point.X + height * point.Y + axis * point.Z;
        static Vector3d Vector(ModelVector3D point) => new(point.X, point.Y, point.Z);
    }

    private static bool TryBuildLayers(SceneGeometry source, HorizontalGrid grid, IReadOnlyList<Tool> tools,
        double bottom, double top, out SceneGeometry? result)
    {
        result = null;
        if (tools.Count == 0 || grid.ReadPrismOutline(source, bottom, top) is not { } outline)
            return false;

        var levels = new List<double> { bottom };
        foreach (double level in tools.SelectMany(tool => new[] { tool.Lower, tool.Upper }).Order())
            if (level - levels[^1] > HeightTolerance && top - level > HeightTolerance)
                levels.Add(level);
        levels.Add(top);

        var sections = new Paths64[levels.Count - 1];
        Int128 area = TwiceArea(outline);
        var footprints = tools.Select(tool => ExtendCoincidentEdges(tool.Footprint, outline)).ToArray();
        bool changed = false;
        for (int i = 0; i < sections.Length; i++)
        {
            double height = (levels[i] + levels[i + 1]) / 2;
            var active = new Paths64();
            for (int j = 0; j < tools.Count; j++)
                if (tools[j].ContainsHeight(height))
                    active.AddRange(footprints[j]);
            if (active.Count == 0)
            {
                sections[i] = outline;
                continue;
            }
            if (Clip(outline, active, ClipType.Intersection) is not { } removed)
                return false;
            if (TwiceArea(removed) <= 0)
            {
                sections[i] = outline;
                continue;
            }
            if (Clip(outline, active, ClipType.Difference) is not { } section || TwiceArea(section) >= area)
                return false;
            sections[i] = section;
            changed = true;
        }
        if (!changed) return false;

        var caps = new List<LayerCap> { new(0, sections[0], Up: false) };
        for (int i = 1; i < levels.Count - 1; i++)
        {
            Paths64 below = sections[i - 1], above = sections[i];
            if (ReferenceEquals(below, above)) continue;
            if (Difference(below, above) is not { } upperCap || Difference(above, below) is not { } lowerCap)
                return false;
            caps.Add(new(i, upperCap, Up: true));
            caps.Add(new(i, lowerCap, Up: false));
        }
        caps.Add(new(levels.Count - 1, sections[^1], Up: true));

        var nestedInterfaces = new bool?[levels.Count];
        if (TryBuild(false, out result)) return true;
        for (int i = 1; i < levels.Count - 1; i++)
        {
            double below = (levels[i - 1] + levels[i]) / 2, above = (levels[i] + levels[i + 1]) / 2;
            bool starts = tools.Any(tool => tool.ContainsHeight(above) && !tool.ContainsHeight(below));
            bool ends = tools.Any(tool => tool.ContainsHeight(below) && !tool.ContainsHeight(above));
            if (starts != ends) nestedInterfaces[i] = starts;
        }
        return nestedInterfaces.Any(up => up.HasValue) && TryBuild(true, out result);

        bool TryBuild(bool repair, out SceneGeometry? geometry)
        {
            geometry = null;
            var boundaries = caps.Where(cap => !nestedInterfaces[cap.Level].HasValue).ToArray();
            // A wall and each adjacent cap must use the same subdivisions of their shared edges.
            Point64[] nodes = sections.Concat(boundaries.Select(cap => cap.Paths))
                .SelectMany(paths => paths).SelectMany(path => path).Distinct().ToArray();
            Edge[][] walls = sections.Select(paths => Subdivide(paths, nodes, repair ? 1 : 0).ToArray()).ToArray();
            var mesh = new LayerMesh(grid);
            for (int i = 0; i < sections.Length; i++)
                mesh.Walls(walls[i], levels[i], levels[i + 1]);
            foreach (var cap in boundaries)
                if (!mesh.Cap(Subdivide(cap.Paths, nodes, repair ? 1 : 0), levels[cap.Level], cap.Up)) return false;
            // A second clipping pass can round a shared intersection differently. Nested layers need
            // a cap only where their wall edges do not cancel, so build that cap from the wall edges.
            for (int i = 1; i < levels.Count - 1; i++)
            {
                if (nestedInterfaces[i] is not { } up) continue;
                Edge[] outside = up ? walls[i - 1] : walls[i];
                Edge[] inside = up ? walls[i] : walls[i - 1];
                var edges = outside.Except(inside).Concat(inside.Except(outside).Select(edge => edge.Reverse));
                if (!mesh.Cap(edges, levels[i], up)) return false;
            }
            if (!mesh.HasPairedEdges()) return false;
            geometry = mesh.Build(source.Id);
            return true;
        }
    }

    private readonly record struct Tool(Path64 Footprint, double Lower, double Upper)
    {
        internal bool ContainsHeight(double height) => height > Lower && height < Upper;
    }

    private readonly record struct LayerCap(int Level, Paths64 Paths, bool Up);

    private static Paths64 ExtendCoincidentEdges(Path64 tool, Paths64 outline)
    {
        const double contactTolerance = 0.0001 * SectionExtrusionFrame.MetresPerMillimetre * GridUnitsPerMetre;
        const double outsideMargin = 2;
        var extended = new Paths64 { tool };
        foreach (var boundary in outline)
        {
            if (TwiceArea(boundary) < 0) continue;
            for (int i = 0; i < boundary.Count; i++)
            {
                Point64 origin = boundary[i], end = boundary[(i + 1) % boundary.Count];
                double dx = end.X - origin.X, dy = end.Y - origin.Y;
                double length = double.Hypot(dx, dy);
                if (!(length > 0)) continue;
                dx /= length;
                dy /= length;
                for (int j = 0; j < tool.Count; j++)
                {
                    Point64 a = tool[j], b = tool[(j + 1) % tool.Count];
                    double first = CrossTrack(a), last = CrossTrack(b);
                    if (Math.Abs(first) > contactTolerance || Math.Abs(last) > contactTolerance ||
                        Math.Max(first, last) <= -outsideMargin) continue;
                    double startStation = AlongEdge(a), endStation = AlongEdge(b);
                    if (Math.Max(startStation, endStation) <= 0 || Math.Min(startStation, endStation) >= length)
                        continue;

                    // Cross the stock boundary by two grid cells so rounding cannot leave a strip.
                    var bridge = new Path64 { a, b, Outside(b, last), Outside(a, first) };
                    Int128 area = TwiceArea(bridge);
                    if (area < 0) bridge.Reverse();
                    if (area != 0) extended.Add(bridge);
                }

                double CrossTrack(Point64 p) => (p.Y - origin.Y) * dx - (p.X - origin.X) * dy;
                double AlongEdge(Point64 p) => (p.X - origin.X) * dx + (p.Y - origin.Y) * dy;
                Point64 Outside(Point64 p, double distance)
                {
                    double move = Math.Max(0, distance + outsideMargin);
                    return new(p.X + (long)Math.Round(dy * move), p.Y - (long)Math.Round(dx * move));
                }
            }
        }
        return extended;
    }

    private static Paths64? Difference(Paths64 left, Paths64 right) =>
        left.Count == 0 || right.Count == 0 ? left : Clip(left, right, ClipType.Difference);

    private static Paths64? Clip(Paths64 outline, Paths64 tools, ClipType type)
    {
        var clipper = new Clipper64 { PreserveCollinear = true };
        clipper.AddSubject(outline);
        clipper.AddClip(tools);
        var result = new Paths64();
        return clipper.Execute(type, FillRule.NonZero, result) ? result : null;
    }

    private static IEnumerable<Edge> Subdivide(Paths64 paths, IReadOnlyList<Point64> nodes, int roundingAllowance)
    {
        foreach (var path in paths)
        {
            for (int i = 0; i < path.Count; i++)
            {
                Point64 a = path[i], b = path[(i + 1) % path.Count], direction = b - a;
                Int128 length = Dot(direction, direction);
                Int128 crossLimit = roundingAllowance * (Math.Abs(direction.X) + Math.Abs(direction.Y));
                var between = new List<(Point64 Point, Int128 Distance)>();
                foreach (Point64 p in nodes)
                {
                    Point64 offset = p - a;
                    Int128 distance = Dot(direction, offset);
                    if (distance <= 0 || distance >= length) continue;
                    Int128 cross = Int128.Abs(Cross(direction, offset));
                    // A corner already on this ring can be close to an adjacent edge after rounding.
                    if (cross == 0 || (cross <= crossLimit && !path.Contains(p)))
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

        internal bool HasPairedEdges() => MeshTopology.HasPairedEdges(vertices, indices);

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
