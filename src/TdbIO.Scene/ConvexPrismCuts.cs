using IOScene;

namespace TdbIO.Scene;

internal static class ConvexPrismCuts
{
    private const double Metres = SectionExtrusionFrame.MetresPerMillimetre;
    private const double PlaneTolerance = 1e-9;
    private const double ToolFrameToleranceMetres = 1e-6;

    internal static SceneGeometry? ApplyThroughContours(SceneGeometry mesh, IReadOnlyList<ModelPartGeometryOperation> operations,
        ProfileCatalogDocument? catalog)
    {
        var cutters = new List<CutPlane[]>();
        foreach (var operation in operations)
        {
            if (operation.Relation.Type != 11 || operation.Operand.GetCenteredPlateGeometry(catalog) is not { Arcs.Count: 0 } tool ||
                Math.Abs(tool.Normal.Z) > 1e-10 || ReadPlanes(mesh, tool) is not { } planes ||
                planes.Any(plane => mesh.Vertices.All(p => plane.Distance(p) >= 0)))
                continue;
            cutters.Add(planes);
        }
        return Apply(mesh, cutters, bounded: false);
    }

    internal static SceneGeometry? ApplyFiniteTools(SceneGeometry mesh, IReadOnlyList<ModelPartGeometryOperation> operations)
    {
        if (operations.Count == 0) return mesh;
        var cutters = new List<CutPlane[]>();
        foreach (var operation in operations)
        {
            if (!operation.IsCut) continue;
            var planes = operation.IsBevelCut && operation.Operand.CenteredPlateGeometry is { } bevel
                ? ReadPlanes(mesh, bevel, bounded: true)
                : ReadRectanglePlanes(operation.Operand);
            if (planes is not null && !planes.Any(plane => mesh.Vertices.All(p => plane.Distance(p) >= 0)))
                cutters.Add(planes);
        }
        return Apply(mesh, cutters, bounded: true);
    }

    private static SceneGeometry? Apply(SceneGeometry mesh, IReadOnlyList<CutPlane[]> cutters, bool bounded)
    {
        if (cutters.Count == 0) return mesh;
        if (TrySubtract(mesh, cutters, bounded, out var result)) return result;
        if (cutters.Count == 1) return mesh;

        // An unresolvable combined boundary can still have independently applicable cuts.
        foreach (var planes in cutters)
        {
            if (!TrySubtract(mesh, [planes], bounded, out result)) continue;
            if (result is null) return null;
            mesh = result;
        }
        return mesh;
    }

    private static CutPlane[]? ReadRectanglePlanes(ModelPart part)
    {
        if (part is not { Type: 11, Subtype: 0, LocalFrame: { } local, StartPoint: { } start, EndPoint: { } end,
                RectangularSection: { } section, RectangularSectionPlacement: { } placement } ||
            SectionExtrusionFrame.Create(local, start, end, ToolFrameToleranceMetres)?.WithOffsets(
                placement.StartOffset, placement.EndOffset, placement.HeightOffset, placement.WidthOffset) is not { } frame ||
            (frame.Start - ToMetres(local.Origin)).Length > ToolFrameToleranceMetres)
            return null;

        Vector3d width = frame.WidthAxis * (section.Width * Metres / 2);
        Vector3d height = frame.HeightAxis * (section.Height * Metres / 2);
        return [new(frame.Start - width, -frame.WidthAxis), new(frame.Start + width, frame.WidthAxis),
            new(frame.Start - height, -frame.HeightAxis), new(frame.Start + height, frame.HeightAxis),
            new(frame.Start, -frame.Axis), new(frame.End, frame.Axis)];
    }

    private static CutPlane[]? ReadPlanes(SceneGeometry mesh, ModelPlateGeometry tool, bool bounded = false)
    {
        Vector3d depth = new(tool.Normal.X, tool.Normal.Y, tool.Normal.Z);
        Vector3d[] loop = tool.NegativeFace.Select(ToMetres).ToArray();
        if (loop.Length < 3)
            return null;
        Vector3d origin = loop[0];
        double thickness = Vector3d.Dot(ToMetres(tool.PositiveFace[0]) - origin, depth);
        if (!(thickness > 0) || (!bounded && mesh.Vertices.Any(point =>
        {
            double station = Vector3d.Dot(point - origin, depth);
            return station < -PlaneTolerance || station > thickness + PlaneTolerance;
        })))
            return null;

        Vector3d center = loop.Aggregate(Vector3d.Zero, (sum, p) => sum + (p - origin)) * (1.0 / loop.Length) + origin;
        var planes = new CutPlane[loop.Length + (bounded ? 2 : 0)];
        for (int i = 0; i < loop.Length; i++)
        {
            var next = loop[(i + 1) % loop.Length];
            Vector3d normal = Vector3d.Cross(next - loop[i], depth).Normalized();
            if (Vector3d.Dot(center - loop[i], normal) > 0)
                normal = -normal;
            var plane = new CutPlane(loop[i], normal);
            // Convex tools have every vertex on the inside of every lateral plane.
            if (plane.Distance(center) >= 0 || loop.Any(p => plane.Distance(p) > 0))
                return null;
            planes[i] = plane;
        }
        if (bounded)
        {
            planes[^2] = new(origin, -depth);
            planes[^1] = new(ToMetres(tool.PositiveFace[0]), depth);
        }
        return planes;
    }

    private static bool TrySubtract(SceneGeometry mesh, IReadOnlyList<CutPlane[]> cutters, bool bounded, out SceneGeometry? result)
    {
        result = mesh;
        var facets = new List<Facet>();
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            Vector3d[] triangle = Triangle(mesh, i);
            Vector3d normal = Vector3d.Cross(triangle[1] - triangle[0], triangle[2] - triangle[0]).Normalized();
            facets.Add(new(triangle, normal));
        }
        bool removed = false;
        foreach (var planes in cutters)
        {
            var outside = new List<Facet>();
            foreach (var facet in facets)
                removed |= SubtractFacet(facet, planes, outside, removeSharedWall: false, skipSeparated: bounded);
            facets = outside;
        }
        if (!removed && !bounded) return false;

        // Take every cut wall from the original solid. Trim overlapping walls before assembling the mesh.
        bool hasWalls = false;
        for (int tool = 0; tool < cutters.Count; tool++)
        {
            if (!ReadWalls(mesh, cutters[tool], bounded, out var walls)) return false;
            for (int other = 0; other < cutters.Count && walls.Count != 0; other++)
            {
                if (other == tool) continue;
                var outside = new List<Facet>();
                foreach (var wall in walls)
                    SubtractFacet(wall, cutters[other], outside, removeSharedWall: other < tool, skipSeparated: bounded);
                walls = outside;
            }
            facets.AddRange(walls);
            hasWalls |= walls.Count > 0;
        }
        if (!removed && !hasWalls) return true;
        return TryAssemble(mesh.Id, mesh.Vertices[0], facets, out result);
    }

    private static bool SubtractFacet(Facet facet, CutPlane[] planes, List<Facet> outside, bool removeSharedWall,
        bool skipSeparated)
    {
        if (skipSeparated && planes.Any(plane => facet.Vertices.All(p => plane.Distance(p) > 0)))
        {
            outside.Add(facet);
            return false;
        }
        Vector3d[]? inside = facet.Vertices;
        foreach (var plane in planes)
        {
            if (inside is null) return false;
            if (inside.All(p => plane.Distance(p) == 0))
            {
                if (Vector3d.Dot(facet.Normal, plane.Normal) > 0 || removeSharedWall) continue;
                outside.Add(new(inside, facet.Normal));
                return false;
            }
            if (Clip(inside, plane, keepInside: false) is { } retained)
                outside.Add(new(retained, facet.Normal));
            inside = Clip(inside, plane, keepInside: true);
        }
        return inside is not null;
    }

    private static bool ReadWalls(SceneGeometry mesh, CutPlane[] planes, bool bounded, out List<Facet> walls)
    {
        walls = [];
        for (int i = 0; i < planes.Length; i++)
        {
            var plane = planes[i];
            if (!PlaneCutMesh.TryClip(mesh, plane.Origin, plane.Normal, out var section, out int firstCap,
                    forPrismWall: bounded))
                return false;
            if (section is null || firstCap < 0) continue;
            for (int index = firstCap; index < section.Indices.Count; index += 3)
            {
                Vector3d[]? wall = Triangle(section, index);
                for (int j = 0; wall is not null && j < planes.Length; j++)
                    if (i != j) wall = Clip(wall, planes[j], keepInside: true);
                if (wall is null) continue;
                Array.Reverse(wall);
                walls.Add(new(wall, -plane.Normal));
            }
        }
        return true;
    }

    private static Vector3d[] Triangle(SceneGeometry mesh, int i) =>
        [mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]]];

    private static Vector3d[]? Clip(Vector3d[] input, CutPlane plane, bool keepInside)
    {
        var polygon = new List<Vector3d>(input.Length + 1);
        Vector3d a = input[^1];
        double da = plane.Distance(a);
        foreach (Vector3d b in input)
        {
            double db = plane.Distance(b);
            if ((da < 0 && db > 0) || (da > 0 && db < 0))
            {
                Vector3d point = a + (b - a) * (da / (da - db));
                polygon.Add(point - plane.Normal * Vector3d.Dot(point - plane.Origin, plane.Normal));
            }
            if (keepInside ? db <= 0 : db >= 0)
                polygon.Add(b);
            a = b;
            da = db;
        }
        return polygon.Count >= 3 ? polygon.ToArray() : null;
    }

    private static bool TryAssemble(int id, Vector3d origin, IReadOnlyList<Facet> facets, out SceneGeometry? mesh)
    {
        const double grid = 1_000_000_000;
        const double maximum = 1e14;
        mesh = null;
        var rings = new List<(GridPoint[] Points, Vector3d Normal)>(facets.Count);
        foreach (var facet in facets)
        {
            var ring = new List<GridPoint>(facet.Vertices.Length);
            foreach (Vector3d vertex in facet.Vertices)
            {
                Vector3d p = (vertex - origin) * grid;
                if (!(Math.Abs(p.X) <= maximum && Math.Abs(p.Y) <= maximum && Math.Abs(p.Z) <= maximum))
                    return false;
                var q = new GridPoint((long)Math.Round(p.X), (long)Math.Round(p.Y), (long)Math.Round(p.Z));
                if (ring.Count == 0 || ring[^1] != q) ring.Add(q);
            }
            if (ring.Count > 1 && ring[0] == ring[^1]) ring.RemoveAt(ring.Count - 1);
            if (ring.Count >= 3) rings.Add((ring.ToArray(), facet.Normal));
        }

        GridPoint[] nodes = rings.SelectMany(ring => ring.Points).Distinct().ToArray();
        var vertices = new List<Vector3d>();
        var normals = new List<Vector3d>();
        var indices = new List<int>();
        var edges = new HashSet<(Vector3d Start, Vector3d End)>();
        foreach (var (ring, normal) in rings)
        {
            var boundary = new List<Vector3d>();
            for (int i = 0; i < ring.Length; i++)
            {
                GridPoint a = ring[i], b = ring[(i + 1) % ring.Length];
                boundary.Add(Lift(a));
                foreach (GridPoint point in Between(a, b, nodes))
                    boundary.Add(Lift(point));
            }
            // An almost collinear facet can collapse into a path traversed in both directions after snapping.
            if (boundary.Count > 3 && boundary.Distinct().Count() < boundary.Count && IsRetraced(boundary))
                continue;
            if (boundary.Count == 3)
            {
                if (!AddTriangle(boundary[0], boundary[1], boundary[2], normal)) return false;
                continue;
            }
            Vector3d center = boundary.Aggregate(Vector3d.Zero, (sum, p) => sum + (p - boundary[0])) *
                (1.0 / boundary.Count) + boundary[0];
            for (int i = 0; i < boundary.Count; i++)
                if (!AddTriangle(center, boundary[i], boundary[(i + 1) % boundary.Count], normal)) return false;
        }
        if (!edges.All(edge => edges.Contains((edge.End, edge.Start))))
            return false;
        mesh = indices.Count == 0 ? null : new SceneGeometry
        {
            Id = id,
            Topology = SceneTopology.Triangles,
            Vertices = vertices,
            Normals = normals,
            Indices = indices,
        };
        return true;

        Vector3d Lift(GridPoint p) => origin + new Vector3d(p.X / grid, p.Y / grid, p.Z / grid);

        bool AddTriangle(Vector3d a, Vector3d b, Vector3d c, Vector3d normal)
        {
            if (!(Vector3d.Dot(Vector3d.Cross(b - a, c - a), normal) > 0) ||
                !edges.Add((a, b)) || !edges.Add((b, c)) || !edges.Add((c, a)))
                return false;
            int first = vertices.Count;
            vertices.AddRange([a, b, c]);
            normals.AddRange([normal, normal, normal]);
            indices.AddRange([first, first + 1, first + 2]);
            return true;
        }
    }

    private static bool IsRetraced(IReadOnlyList<Vector3d> boundary)
    {
        var unmatched = new HashSet<(Vector3d Start, Vector3d End)>();
        for (int i = 0; i < boundary.Count; i++)
        {
            var a = boundary[i];
            var b = boundary[(i + 1) % boundary.Count];
            if (!unmatched.Remove((b, a)) && !unmatched.Add((a, b)))
                return false;
        }
        return unmatched.Count == 0;
    }

    private static IEnumerable<GridPoint> Between(GridPoint a, GridPoint b, IReadOnlyList<GridPoint> nodes)
    {
        GridPoint d = b - a;
        Int128 length = d.Dot(d);
        // Edges clipped independently can differ from their supporting line by a grid unit after snapping.
        long tolerance = 2 * (Math.Abs(d.X) + Math.Abs(d.Y) + Math.Abs(d.Z));
        var between = new List<(GridPoint Point, Int128 Station)>();
        foreach (GridPoint p in nodes)
        {
            GridPoint v = p - a;
            Int128 station = d.Dot(v);
            if (station <= 0 || station >= length ||
                Int128.Abs((Int128)d.Y * v.Z - (Int128)d.Z * v.Y) > tolerance ||
                Int128.Abs((Int128)d.Z * v.X - (Int128)d.X * v.Z) > tolerance ||
                Int128.Abs((Int128)d.X * v.Y - (Int128)d.Y * v.X) > tolerance)
                continue;
            between.Add((p, station));
        }
        return between.OrderBy(p => p.Station).Select(p => p.Point);
    }

    private readonly record struct CutPlane(Vector3d Origin, Vector3d Normal)
    {
        internal double Distance(Vector3d p)
        {
            double distance = Vector3d.Dot(p - Origin, Normal);
            return Math.Abs(distance) <= PlaneTolerance ? 0 : distance;
        }
    }

    private readonly record struct Facet(Vector3d[] Vertices, Vector3d Normal);

    private readonly record struct GridPoint(long X, long Y, long Z)
    {
        public static GridPoint operator -(GridPoint a, GridPoint b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        internal Int128 Dot(GridPoint b) => (Int128)X * b.X + (Int128)Y * b.Y + (Int128)Z * b.Z;
    }

    private static Vector3d ToMetres(ModelVector3D point) => new(point.X * Metres, point.Y * Metres, point.Z * Metres);
}
