using IOScene;

namespace TdbIO.Scene;

internal static class TaperedRectangularCuts
{
    private const double Metres = SectionExtrusionFrame.MetresPerMillimetre;
    private const double Tolerance = 1e-8;
    private const double ContactTolerance = 1e-7;

    internal static SceneGeometry Apply(SceneGeometry source, IReadOnlyList<ModelPartGeometryOperation> operations)
    {
        if (source.Normals is not { } sourceNormals) return source;
        var tools = operations.Where(operation => operation.IsCut)
            .Select(operation => ReadTool(operation.Operand)).OfType<Tool>().ToArray();
        if (tools.Length == 0) return source;

        var triangles = new Triangle[source.Indices.Count / 3];
        for (int i = 0; i < triangles.Length; i++)
            triangles[i] = new(i, source.Vertices[source.Indices[3 * i]], source.Vertices[source.Indices[3 * i + 1]],
                source.Vertices[source.Indices[3 * i + 2]]);

        var faces = new Dictionary<int, Face>();
        var openings = new List<(Face Face, Cavity Cavity)>();
        foreach (var tool in tools)
        {
            var mouthPlane = new Plane(tool.Frame.End, tool.Frame.Axis);
            var patch = triangles.Where(triangle => triangle.On(mouthPlane)).ToArray();
            if (patch.Length == 0) continue;
            int key = patch[0].Index;
            if (!faces.TryGetValue(key, out var face))
            {
                if (Face.Create(patch) is not { } planarFace) continue;
                faces.Add(key, face = planarFace);
            }
            if (face.ReadCavity(tool, triangles) is { } cavity)
                openings.Add((face, cavity));
        }
        if (openings.Count == 0) return source;

        // Leave tools with intersecting bounds for a joint Boolean.
        var conflicts = new bool[openings.Count];
        for (int i = 0; i < openings.Count; i++)
            for (int j = 0; j < i; j++)
                if (openings[i].Cavity.Bounds.Overlaps(openings[j].Cavity.Bounds))
                    conflicts[i] = conflicts[j] = true;

        var vertices = source.Vertices.ToList();
        var normals = sourceNormals.ToList();
        var indices = new List<int>();
        var replaced = new HashSet<int>();
        foreach (var group in openings.Where((_, index) => !conflicts[index]).GroupBy(opening => opening.Face))
        {
            var cavities = group.Select(opening => opening.Cavity).ToArray();
            if (group.Key.Indices.Overlaps(replaced) ||
                !group.Key.Append(cavities, vertices, normals, indices))
                continue;
            replaced.UnionWith(group.Key.Indices);
        }
        if (replaced.Count == 0) return source;
        for (int i = 0; i < triangles.Length; i++)
            if (!replaced.Contains(i))
                indices.AddRange([source.Indices[3 * i], source.Indices[3 * i + 1], source.Indices[3 * i + 2]]);
        if (!MeshTopology.HasPairedEdges(vertices, indices)) return source;
        return new SceneGeometry
        {
            Id = source.Id,
            Topology = SceneTopology.Triangles,
            Vertices = vertices,
            Normals = normals,
            Indices = indices,
        };
    }

    private static Tool? ReadTool(ModelPart part)
    {
        if (part is not
            {
                Type: 11, Subtype: 0, HasDefaultPositioning: true, TaperedRectangularSection: { } section,
                LocalFrame: { } local, StartPoint: { } start, EndPoint: { } end,
            } ||
            SectionExtrusionFrame.Create(local, start, end) is not { } frame ||
            !IsUsable(section.Start) || !IsUsable(section.End))
            return null;
        var origin = new Vector3d(local.Origin.X * Metres, local.Origin.Y * Metres, local.Origin.Z * Metres);
        return (frame.Start - origin).Length <= Tolerance ? new(frame, section) : null;

        static bool IsUsable(ModelRectangularSection value) =>
            value.Height > 0 && value.Width > 0 && double.IsFinite(value.Height) && double.IsFinite(value.Width);
    }

    private sealed record Tool(SectionExtrusionFrame Frame, ModelTaperedRectangularSection Section);

    private readonly record struct Plane(Vector3d Origin, Vector3d Normal)
    {
        internal double Distance(Vector3d point) => Vector3d.Dot(point - Origin, Normal);
    }

    private readonly record struct Triangle(int Index, Vector3d A, Vector3d B, Vector3d C)
    {
        internal Vector3d Normal => Vector3d.Cross(B - A, C - A).Normalized();
        internal Box Bounds => Box.FromPoints([A, B, C]);

        internal bool On(Plane plane) =>
            Math.Abs(plane.Distance(A)) <= ContactTolerance && Math.Abs(plane.Distance(B)) <= ContactTolerance &&
            Math.Abs(plane.Distance(C)) <= ContactTolerance && Vector3d.Dot(Normal, plane.Normal) > 1 - Tolerance;

        internal bool Contains(Vector3d point, Vector3d normal) =>
            Side(A, B, point, normal) >= -Tolerance && Side(B, C, point, normal) >= -Tolerance &&
            Side(C, A, point, normal) >= -Tolerance;

        private static double Side(Vector3d a, Vector3d b, Vector3d point, Vector3d normal) =>
            Vector3d.Dot(Vector3d.Cross((b - a).Normalized(), point - a), normal);

        internal bool Touches(Cavity cavity)
        {
            if (!cavity.Bounds.Overlaps(Bounds)) return false;
            Span<Vector3d> vertices = stackalloc Vector3d[10];
            Span<Vector3d> clipped = stackalloc Vector3d[10];
            vertices[0] = A;
            vertices[1] = B;
            vertices[2] = C;
            int count = 3;
            foreach (var plane in cavity.Planes)
            {
                Vector3d a = vertices[count - 1];
                double da = plane.Distance(a) - Tolerance;
                int written = 0;
                for (int i = 0; i < count; i++)
                {
                    Vector3d b = vertices[i];
                    double db = plane.Distance(b) - Tolerance;
                    if ((da < 0 && db > 0) || (da > 0 && db < 0))
                        clipped[written++] = a + (b - a) * (da / (da - db));
                    if (db <= 0) clipped[written++] = b;
                    a = b;
                    da = db;
                }
                if (written == 0) return false;
                clipped[..written].CopyTo(vertices);
                count = written;
            }
            return true;
        }
    }

    private readonly record struct Box(Vector3d Lower, Vector3d Upper)
    {
        internal static Box FromPoints(ReadOnlySpan<Vector3d> points)
        {
            Vector3d lo = points[0], hi = points[0];
            foreach (Vector3d p in points)
            {
                lo = new(Math.Min(lo.X, p.X), Math.Min(lo.Y, p.Y), Math.Min(lo.Z, p.Z));
                hi = new(Math.Max(hi.X, p.X), Math.Max(hi.Y, p.Y), Math.Max(hi.Z, p.Z));
            }
            return new(lo, hi);
        }

        internal bool Overlaps(Box other) =>
            Lower.X <= other.Upper.X + Tolerance && other.Lower.X <= Upper.X + Tolerance &&
            Lower.Y <= other.Upper.Y + Tolerance && other.Lower.Y <= Upper.Y + Tolerance &&
            Lower.Z <= other.Upper.Z + Tolerance && other.Lower.Z <= Upper.Z + Tolerance;
    }

    private sealed class Cavity(Vector3d[] floor, Vector3d[] mouth, Plane[] planes, Box bounds)
    {
        internal Vector3d[] Floor { get; } = floor;
        internal Vector3d[] Mouth { get; } = mouth;
        internal Plane[] Planes { get; } = planes;
        internal Box Bounds { get; } = bounds;

        internal static Cavity Create(Tool tool, Plane face)
        {
            var frame = tool.Frame;
            Vector3d[] start = Corners(frame.Start, tool.Section.Start);
            Vector3d[] end = Corners(frame.End, tool.Section.End);
            // Align the contact edge with the actual face within the mesh tolerance.
            for (int i = 0; i < 4; i++)
                end[i] -= frame.Axis * (face.Distance(end[i]) / Vector3d.Dot(frame.Axis, face.Normal));
            Plane[] planes = [new(frame.Start, -frame.Axis), face, default, default, default, default];
            for (int i = 0; i < 4; i++)
            {
                int next = (i + 1) % 4;
                planes[i + 2] = new(start[i], Vector3d.Cross(start[next] - start[i], end[i] - start[i]).Normalized());
            }
            return new(start, end, planes, Box.FromPoints([.. start, .. end]));

            Vector3d[] Corners(Vector3d center, ModelRectangularSection section)
            {
                double w = section.Width / 2, h = section.Height / 2;
                return [frame.At(center, new(-w, -h)), frame.At(center, new(w, -h)),
                    frame.At(center, new(w, h)), frame.At(center, new(-w, h))];
            }
        }

        internal bool TouchesMouth(Vector3d a, Vector3d b)
        {
            // The segment and the mouth are on the same face. Clip by the four side planes.
            for (int i = 2; i < Planes.Length; i++)
            {
                double da = Planes[i].Distance(a) - Tolerance, db = Planes[i].Distance(b) - Tolerance;
                if (da > 0 && db > 0) return false;
                if (da > 0 || db > 0)
                {
                    Vector3d p = a + (b - a) * (da / (da - db));
                    if (da > 0) a = p;
                    else b = p;
                }
            }
            return true;
        }

        internal void Append(List<Vector3d> vertices, List<Vector3d> normals, List<int> indices)
        {
            AddTriangle(Floor[0], Floor[1], Floor[2]);
            AddTriangle(Floor[0], Floor[2], Floor[3]);
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                AddTriangle(Floor[j], Floor[i], Mouth[i]);
                AddTriangle(Floor[j], Mouth[i], Mouth[j]);
            }

            void AddTriangle(Vector3d a, Vector3d b, Vector3d c)
            {
                Vector3d normal = Vector3d.Cross(b - a, c - a).Normalized();
                int first = vertices.Count;
                vertices.AddRange([a, b, c]);
                normals.AddRange([normal, normal, normal]);
                indices.AddRange([first, first + 1, first + 2]);
            }
        }
    }

    private sealed class Face(Plane plane, Triangle[] patch, HashSet<(Vector3d Start, Vector3d End)> perimeter)
    {
        internal HashSet<int> Indices { get; } = patch.Select(triangle => triangle.Index).ToHashSet();

        internal static Face? Create(Triangle[] patch)
        {
            var plane = new Plane(patch[0].A, patch[0].Normal);
            var boundary = new HashSet<(Vector3d, Vector3d)>();
            foreach (var triangle in patch)
                if (!Add(triangle.A, triangle.B) || !Add(triangle.B, triangle.C) || !Add(triangle.C, triangle.A))
                    return null;
            return new(plane, patch, boundary);

            bool Add(Vector3d a, Vector3d b) => boundary.Remove((b, a)) || boundary.Add((a, b));
        }

        internal Cavity? ReadCavity(Tool tool, Triangle[] triangles)
        {
            Vector3d center = tool.Frame.End;
            if (Math.Abs(plane.Distance(center)) > ContactTolerance ||
                !patch.Any(triangle => triangle.Contains(center, plane.Normal)))
                return null;
            var cavity = Cavity.Create(tool, plane);
            // A contained mouth and a cavity free of other boundary faces put the pocket inside the solid.
            if (cavity.Mouth.Any(point => Math.Abs(Vector3d.Dot(point - center, tool.Frame.Axis)) > ContactTolerance) ||
                perimeter.Any(edge => cavity.TouchesMouth(edge.Start, edge.End)) ||
                triangles.Any(triangle => !Indices.Contains(triangle.Index) && triangle.Touches(cavity)))
                return null;
            return cavity;
        }

        internal bool Append(Cavity[] cavities, List<Vector3d> vertices, List<Vector3d> normals, List<int> indices)
        {
            var points = new List<Vector3d>();
            var ids = new Dictionary<Vector3d, int>();
            var boundary = new List<(int Start, int End)>();
            foreach (var (start, end) in perimeter)
                boundary.Add((PointId(end), PointId(start)));
            foreach (var cavity in cavities)
                for (int i = 0; i < cavity.Mouth.Length; i++)
                    boundary.Add((PointId(cavity.Mouth[i]), PointId(cavity.Mouth[(i + 1) % 4])));

            var capVertices = new List<Vector3d>();
            var capNormals = new List<Vector3d>();
            var capIndices = new List<int>();
            if (!PlaneCutCap.Append(points, plane.Normal, boundary, capVertices, capNormals, capIndices))
                return false;
            int offset = vertices.Count;
            vertices.AddRange(capVertices);
            normals.AddRange(capNormals);
            indices.AddRange(capIndices.Select(index => offset + index));
            foreach (var cavity in cavities)
                cavity.Append(vertices, normals, indices);
            return true;

            int PointId(Vector3d p)
            {
                if (ids.TryGetValue(p, out int id)) return id;
                id = points.Count;
                points.Add(p);
                ids.Add(p, id);
                return id;
            }
        }
    }
}
