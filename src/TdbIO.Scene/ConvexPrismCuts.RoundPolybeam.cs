using IOScene;

namespace TdbIO.Scene;

internal static partial class ConvexPrismCuts
{
    private const int SweepRingSize = 16;
    // A saved tool end can sit slightly off the mesh face because the two placements
    // are decoded independently. Align such an end by sliding its straight generators.
    private const double EndPlaneTolerance = 0.00002;

    internal static SceneGeometry ApplyRoundPolybeamCuts(SceneGeometry mesh, IReadOnlyList<ModelPartGeometryOperation> operations)
    {
        foreach (var operation in operations)
            if (operation.ResolveRoundPolybeamCutGeometry() is { } cut &&
                SubtractOpenRoundSweep(mesh, cut) is { } clipped)
                mesh = clipped;
        return mesh;
    }

    private static SceneGeometry? SubtractOpenRoundSweep(SceneGeometry mesh, ModelRoundPolybeamCutGeometry tool)
    {
        return ReadSweepRings(tool) is { } sweep
            ? SubtractRoundSweep(mesh, sweep.Rings, sweep.StartDirection, sweep.EndDirection, requireThrough: false)
            : null;
    }

    private static SceneGeometry? SubtractRoundSweep(SceneGeometry mesh, Vector3d[][] rings,
        Vector3d startDirection, Vector3d endDirection, bool requireThrough, bool limitToFootprint = false,
        IReadOnlyList<Vector3d[][]>? roundComponents = null, bool useReferencePlane = false,
        bool allowShortenedPassage = false)
    {
        if (mesh.Normals is not { } normals) return null;
        double passageLength = allowShortenedPassage
            ? Vector3d.Dot(CenterOf(rings[^1]) - CenterOf(rings[0]), endDirection)
            : 0;
        var start = FindOpeningPatch(mesh, rings[0], startDirection, limitToFootprint,
            roundComponents?.Select(component => component[0]).ToArray(), useReferencePlane, passageLength);
        var end = FindOpeningPatch(mesh, rings[^1], endDirection, limitToFootprint,
            roundComponents?.Select(component => component[^1]).ToArray(), useReferencePlane, passageLength);
        if ((start is null && end is null) || (requireThrough && (start is null || end is null))) return null;
        if (allowShortenedPassage && (start is null || end is null || Enumerable.Range(0, rings[0].Length).Any(i =>
                Vector3d.Dot(end.Ring[i] - start.Ring[i], endDirection) <= 0)))
            return null;
        if (start is not null) rings[0] = start.Ring;
        if (end is not null) rings[^1] = end.Ring;

        // Once an opening is verified, the connected sweep lies inside the host
        // unless it crosses another face. Check just the triangles near the sweep.
        var removed = new HashSet<int>();
        if (start is not null) removed.UnionWith(start.Triangles);
        if (end is not null)
        {
            if (end.Triangles.Any(removed.Contains)) return null;
            removed.UnionWith(end.Triangles);
        }
        if (roundComponents is null)
        {
            if (SweepCrossesRemainingFaces(mesh, rings, removed)) return null;
        }
        else if (start is null || end is null || roundComponents.Any(component =>
            SweepCrossesRemainingFaces(mesh,
                [AlignOpeningRing(component[0], startDirection, start.Ring[0], start.Normal),
                 AlignOpeningRing(component[^1], endDirection, end.Ring[0], end.Normal)], removed)))
        {
            return null;
        }

        var vertices = mesh.Vertices.ToList();
        var vertexNormals = normals.ToList();
        var indices = new List<int>(mesh.Indices.Count);
        for (int i = 0; i < mesh.Indices.Count; i += 3)
            if (!removed.Contains(i))
                indices.AddRange([mesh.Indices[i], mesh.Indices[i + 1], mesh.Indices[i + 2]]);

        if (!AppendPatch(start) || !AppendPatch(end)) return null;
        for (int i = 1; i < rings.Length; i++)
        {
            var a = rings[i - 1];
            var b = rings[i];
            for (int j = 0; j < a.Length; j++)
            {
                int next = (j + 1) % a.Length;
                if (rings.Length == 2)
                {
                    var normal = Vector3d.Cross(b[next] - a[j], a[next] - a[j]).Normalized();
                    int first = vertices.Count;
                    vertices.AddRange([a[j], b[j], b[next], a[next]]);
                    vertexNormals.AddRange([normal, normal, normal, normal]);
                    indices.AddRange([first, first + 2, first + 3, first, first + 1, first + 2]);
                }
                else
                {
                    AppendTriangle(a[j], b[next], a[next]);
                    AppendTriangle(a[j], b[j], b[next]);
                }
            }
        }
        if (start is null) AppendBlindEnd(rings[0], reverse: false);
        if (end is null) AppendBlindEnd(rings[^1], reverse: true);
        if (!MeshTopology.HasPairedEdges(vertices, indices)) return null;

        return new SceneGeometry
        {
            Id = mesh.Id, Topology = SceneTopology.Triangles,
            Vertices = vertices, Normals = vertexNormals, Indices = indices,
        };

        // Clipper can exhaust memory on a bent opening after earlier cuts reshape its face.
        bool AppendPatch(OpeningPatch? patch) => patch is null || PlaneCutCap.AppendOpeningPatch(patch.Points,
            patch.Normal, patch.Boundary, vertices, vertexNormals, indices, tessellate: true);

        void AppendBlindEnd(Vector3d[] ring, bool reverse)
        {
            for (int i = 1; i + 1 < ring.Length; i++)
                AppendTriangle(ring[0], ring[reverse ? i + 1 : i], ring[reverse ? i : i + 1]);
        }

        void AppendTriangle(Vector3d a, Vector3d b, Vector3d c)
        {
            Vector3d normal = Vector3d.Cross(b - a, c - a).Normalized();
            int first = vertices.Count;
            vertices.AddRange([a, b, c]);
            vertexNormals.AddRange([normal, normal, normal]);
            indices.AddRange([first, first + 1, first + 2]);
        }
    }

    private static (Vector3d[][] Rings, Vector3d StartDirection, Vector3d EndDirection)? ReadSweepRings(
        ModelRoundPolybeamCutGeometry tool)
    {
        var sweep = tool.Sweep;
        if (sweep.LegStart is not { } legStart || sweep.LegEnd is not { } legEnd ||
            tool.TrimmingPlanes is not [var trim])
            return null;

        Vector3d first = ToMetres(legStart), start = ToMetres(sweep.ArcStart), end = ToMetres(sweep.ArcEnd),
            last = ToMetres(legEnd), center = ToMetres(sweep.Arc.Center);
        var normal = new Vector3d(sweep.Arc.Normal.X, sweep.Arc.Normal.Y, sweep.Arc.Normal.Z);
        Vector3d radial = (start - center).Normalized(), endRadial = (end - center).Normalized();
        Vector3d advance = Vector3d.Cross(normal, radial), endAdvance = Vector3d.Cross(normal, endRadial);
        double radius = sweep.Section.OuterDiameter * (Metres / 2);
        double arcRadius = sweep.Arc.Radius * Metres;
        double maxStep = CircularArcSampling.MaxStep(arcRadius, Math.PI / 6);
        int steps = (int)Math.Clamp(Math.Ceiling(sweep.Arc.SweepRadians / maxStep), 1, 1024);
        var rings = new Vector3d[steps + 3][];
        rings[0] = Ring(first, radial);
        rings[1] = Ring(start, radial);
        for (int i = 1; i < steps; i++)
        {
            var (sin, cos) = Math.SinCos(i * sweep.Arc.SweepRadians / steps);
            var direction = radial * cos + advance * sin;
            rings[i + 1] = Ring(center + direction * arcRadius, direction);
        }
        rings[^2] = Ring(end, endRadial);
        var lastRing = Ring(last, endRadial);
        var plane = ToCutPlane(trim);
        if (rings.Take(rings.Length - 1).Any(ring => ring.Any(point => plane.Distance(point) >= 0)) ||
            lastRing.Any(point => plane.Distance(point) <= 0))
            return null;

        double projection = Vector3d.Dot(endAdvance, plane.Normal);
        if (!(projection > 0)) return null;
        rings[^1] = lastRing.Select(point => point - endAdvance * (plane.Distance(point) / projection)).ToArray();
        return (rings, -advance, endAdvance);

        Vector3d[] Ring(Vector3d point, Vector3d direction)
        {
            var ring = new Vector3d[SweepRingSize];
            for (int j = 0; j < ring.Length; j++)
            {
                var (sin, cos) = Math.SinCos(j * Math.Tau / ring.Length);
                ring[j] = point + (direction * cos - normal * sin) * radius;
            }
            return ring;
        }
    }

    private static OpeningPatch? FindOpeningPatch(SceneGeometry mesh, Vector3d[] ring, Vector3d outward,
        bool limitToFootprint, Vector3d[][]? components, bool useReferencePlane, double passageLength)
    {
        Vector3d[] anchor = components?[0] ?? ring;
        Vector3d center = CenterOf(anchor);
        Vector3d capNormal = Vector3d.Cross(anchor[1] - anchor[0], anchor[2] - anchor[0]).Normalized();
        if (Vector3d.Dot(capNormal, outward) < 0) capNormal = -capNormal;

        CutPlane? face = null;
        double nearest = EndPlaneTolerance;
        double faceTolerance = 0;
        const double referenceTolerance = BoltHoleOutline.FaceToleranceMetres;
        var reference = new CutPlane(center, capNormal);
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            var (a, b, c) = VerticesOf(mesh, i);
            if (!ContainsNear(center.X, a.X, b.X, c.X) || !ContainsNear(center.Y, a.Y, b.Y, c.Y) ||
                !ContainsNear(center.Z, a.Z, b.Z, c.Z))
                continue;
            var normal = Vector3d.Cross(b - a, c - a).Normalized();
            if (Vector3d.Dot(normal, capNormal) < 1 - 1e-8) continue;
            double distance = Vector3d.Dot(center - a, normal);
            if (Math.Abs(distance) > nearest || !ContainsTriangle(center - normal * distance, a, b, c, normal,
                    useReferencePlane ? referenceTolerance : 0))
                continue;
            // Solid cuts can round neighbouring triangles on the same face in different directions.
            bool useReference = useReferencePlane && Math.Abs(reference.Distance(a)) <= referenceTolerance &&
                Math.Abs(reference.Distance(b)) <= referenceTolerance &&
                Math.Abs(reference.Distance(c)) <= referenceTolerance;
            face = useReference ? reference : new(a, normal);
            faceTolerance = useReference ? referenceTolerance : 0;
            nearest = Math.Abs(distance);
        }
        bool shortened = face is null && passageLength > 0;
        if (shortened)
        {
            face = FindShortenedOpeningFace(mesh, center, outward, passageLength);
            faceTolerance = referenceTolerance;
        }
        if (face is not { } plane) return null;

        double alignment = Vector3d.Dot(outward, plane.Normal);
        if (!(alignment > 0)) return null;
        var aligned = AlignOpeningRing(ring, outward, plane.Origin, plane.Normal);
        if (shortened && Enumerable.Range(0, ring.Length).Any(i =>
            {
                double inward = Vector3d.Dot(ring[i] - aligned[i], outward);
                return inward < -referenceTolerance || inward >= passageLength;
            }))
            return null;
        ring = aligned;
        double winding = 0;
        for (int i = 1; i + 1 < ring.Length; i++)
            winding += Vector3d.Dot(Vector3d.Cross(ring[i] - ring[0], ring[i + 1] - ring[0]), plane.Normal);
        var footprint = winding > 0 ? ring : Enumerable.Reverse(ring).ToArray();
        (Vector3d Center, CutPlane[] Sides)[] regions = components is null
            ? [(center, ReadOpeningSides(footprint, plane.Normal))]
            : components.Select(component =>
            {
                var outline = AlignOpeningRing(component, outward, plane.Origin, plane.Normal);
                if (Vector3d.Dot(Vector3d.Cross(outline[1] - outline[0], outline[2] - outline[0]), plane.Normal) < 0)
                    Array.Reverse(outline);
                return (CenterOf(outline), ReadOpeningSides(outline, plane.Normal));
            }).ToArray();
        var points = new List<Vector3d>();
        var pointIds = new Dictionary<Vector3d, int>();
        var boundary = new HashSet<(int Start, int End)>();
        var triangles = new List<int>();
        var bounds = SweepBounds.Read(ring, Math.Max(PlaneTolerance, faceTolerance));
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            var (a, b, c) = VerticesOf(mesh, i);
            if (!bounds.Overlaps(a, b, c) || Math.Abs(plane.Distance(a)) > faceTolerance ||
                Math.Abs(plane.Distance(b)) > faceTolerance || Math.Abs(plane.Distance(c)) > faceTolerance ||
                Vector3d.Dot(Vector3d.Cross(b - a, c - a), plane.Normal) <= 0)
                continue;
            // A triangle that only overlaps the bounding box can pinch the patch at a shared vertex.
            if (limitToFootprint && !regions.Any(region => ContainsTriangle(region.Center, a, b, c, plane.Normal) ||
                MeetsConvexFootprint(a, b, region.Sides) || MeetsConvexFootprint(b, c, region.Sides) ||
                MeetsConvexFootprint(c, a, region.Sides)))
                continue;
            triangles.Add(i);
            if (!AppendEdge(b, a) || !AppendEdge(c, b) || !AppendEdge(a, c))
                return null;
        }

        if (triangles.Count == 0 || boundary.Any(edge => regions.Any(region =>
                MeetsConvexFootprint(points[edge.Start], points[edge.End], region.Sides))))
            return null;
        for (int j = 0; j < footprint.Length; j++)
            if (!AppendEdge(footprint[j], footprint[(j + 1) % footprint.Length]))
                return null;
        return new OpeningPatch(triangles, points, boundary, ring, plane.Normal);

        bool AppendEdge(Vector3d a, Vector3d b)
        {
            int i = Id(a), j = Id(b);
            return boundary.Remove((j, i)) || boundary.Add((i, j));
        }

        int Id(Vector3d point)
        {
            if (pointIds.TryGetValue(point, out int found)) return found;
            int id = points.Count;
            pointIds.Add(point, id);
            points.Add(point);
            return id;
        }

        static bool ContainsNear(double value, double a, double b, double c) =>
            value >= Math.Min(a, Math.Min(b, c)) - EndPlaneTolerance &&
            value <= Math.Max(a, Math.Max(b, c)) + EndPlaneTolerance;
    }

    private static CutPlane? FindShortenedOpeningFace(SceneGeometry mesh, Vector3d endpoint, Vector3d outward,
        double length)
    {
        // A solid cut can move the first outward-facing surface inside the confirmed interval.
        const double tolerance = BoltHoleOutline.FaceToleranceMetres;
        CutPlane? face = null;
        double nearest = length;
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            var (a, b, c) = VerticesOf(mesh, i);
            var normal = Vector3d.Cross(b - a, c - a).Normalized();
            double alignment = Vector3d.Dot(normal, outward);
            if (!(alignment > 0)) continue;
            double inward = Vector3d.Dot(endpoint - a, normal) / alignment;
            if (inward < -tolerance || inward >= nearest ||
                !ContainsTriangle(endpoint - outward * inward, a, b, c, normal, tolerance))
                continue;
            nearest = inward;
            face = new(a, normal);
        }
        return face;
    }

    private static Vector3d[] AlignOpeningRing(Vector3d[] ring, Vector3d outward, Vector3d origin, Vector3d normal)
    {
        double alignment = Vector3d.Dot(outward, normal);
        return ring.Select(point => point - outward * (Vector3d.Dot(point - origin, normal) / alignment)).ToArray();
    }

    private static CutPlane[] ReadOpeningSides(Vector3d[] footprint, Vector3d normal)
    {
        var sides = new CutPlane[footprint.Length];
        for (int i = 0; i < sides.Length; i++)
        {
            var edge = footprint[(i + 1) % footprint.Length] - footprint[i];
            sides[i] = new(footprint[i], Vector3d.Cross(edge, normal).Normalized());
        }
        return sides;
    }

    private static bool MeetsConvexFootprint(Vector3d a, Vector3d b, CutPlane[] sides)
    {
        foreach (var side in sides)
        {
            double da = side.Distance(a), db = side.Distance(b);
            if (da > 0 && db > 0) return false;
            if (da > 0) a += (b - a) * (da / (da - db));
            if (db > 0) b += (a - b) * (db / (db - da));
        }
        return true;
    }

    private static bool SweepCrossesRemainingFaces(SceneGeometry mesh, Vector3d[][] rings, HashSet<int> removed)
    {
        for (int band = 1; band < rings.Length; band++)
        {
            var a = rings[band - 1];
            var b = rings[band];
            Vector3d center = (CenterOf(a) + CenterOf(b)) * 0.5;
            var planes = new CutPlane[a.Length + 2];
            planes[^2] = BandPlane(a[0], a[1], a[2]);
            planes[^1] = BandPlane(b[0], b[1], b[2]);
            for (int i = 0; i < a.Length; i++)
                planes[i] = BandPlane(a[i], a[(i + 1) % a.Length], b[i]);
            if (planes.Any(plane => plane.Normal == Vector3d.Zero ||
                a.Any(point => plane.Distance(point) > 0) || b.Any(point => plane.Distance(point) > 0)))
                return true;

            var bounds = SweepBounds.Read(a.Concat(b));
            for (int i = 0; i < mesh.Indices.Count; i += 3)
            {
                if (removed.Contains(i)) continue;
                var (u, v, w) = VerticesOf(mesh, i);
                if (!bounds.Overlaps(u, v, w) ||
                    planes.Any(plane => plane.Distance(u) > 0 && plane.Distance(v) > 0 && plane.Distance(w) > 0))
                    continue;
                Vector3d[]? contact = [u, v, w];
                foreach (var plane in planes)
                {
                    contact = Clip(contact, plane, keepInside: true);
                    if (contact is null) break;
                }
                if (contact is not null) return true;
            }

            CutPlane BandPlane(Vector3d p, Vector3d q, Vector3d r)
            {
                var normal = Vector3d.Cross(q - p, r - p).Normalized();
                return new(p, Vector3d.Dot(center - p, normal) > 0 ? -normal : normal);
            }
        }
        return false;
    }

    private static bool ContainsTriangle(Vector3d p, Vector3d a, Vector3d b, Vector3d c, Vector3d normal,
        double edgeTolerance = 0)
    {
        return Inside(a, b) && Inside(b, c) && Inside(c, a);

        bool Inside(Vector3d start, Vector3d end)
        {
            var edge = end - start;
            double area = Vector3d.Dot(Vector3d.Cross(edge, p - start), normal);
            return area >= 0 ||
                (edgeTolerance > 0 && area * area <= edgeTolerance * edgeTolerance * edge.LengthSquared);
        }
    }

    private static (Vector3d A, Vector3d B, Vector3d C) VerticesOf(SceneGeometry mesh, int index) =>
        (mesh.Vertices[mesh.Indices[index]], mesh.Vertices[mesh.Indices[index + 1]], mesh.Vertices[mesh.Indices[index + 2]]);

    private static Vector3d CenterOf(Vector3d[] ring) =>
        ring[0] + ring.Aggregate(Vector3d.Zero, (sum, vertex) => sum + (vertex - ring[0])) * (1d / ring.Length);

    private sealed record OpeningPatch(List<int> Triangles, List<Vector3d> Points, HashSet<(int Start, int End)> Boundary,
        Vector3d[] Ring, Vector3d Normal);

    private readonly record struct SweepBounds(Vector3d Min, Vector3d Max)
    {
        internal static SweepBounds Read(IEnumerable<Vector3d> points, double tolerance = PlaneTolerance)
        {
            var vertices = points.ToArray();
            return new(new(vertices.Min(p => p.X) - tolerance, vertices.Min(p => p.Y) - tolerance,
                    vertices.Min(p => p.Z) - tolerance),
                new(vertices.Max(p => p.X) + tolerance, vertices.Max(p => p.Y) + tolerance,
                    vertices.Max(p => p.Z) + tolerance));
        }

        internal bool Overlaps(Vector3d a, Vector3d b, Vector3d c) =>
            Math.Min(a.X, Math.Min(b.X, c.X)) <= Max.X && Math.Max(a.X, Math.Max(b.X, c.X)) >= Min.X &&
            Math.Min(a.Y, Math.Min(b.Y, c.Y)) <= Max.Y && Math.Max(a.Y, Math.Max(b.Y, c.Y)) >= Min.Y &&
            Math.Min(a.Z, Math.Min(b.Z, c.Z)) <= Max.Z && Math.Max(a.Z, Math.Max(b.Z, c.Z)) >= Min.Z;
    }
}
