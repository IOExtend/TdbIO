namespace TdbIO;

public sealed partial class LegacyReferenceZKitTriangleLookup
{
    private static List<int>? ResolveTexturedTriangles(LegacyReferenceInstance instance, LegacyReferenceMesh definition,
        LegacyReferenceZKitMesh saved, IReadOnlyList<int> triangles, bool recoverCollapsed, out bool skippedCollapsed)
    {
        var source = definition.Vertices;
        var placed = source.Select(point => PlaceOffset(instance, point, saved.Origin)).ToArray();
        var holes = definition.Polygons.Where(polygon => polygon.OuterContourIndex.HasValue)
            .ToLookup(polygon => polygon.OuterContourIndex.GetValueOrDefault());
        var outerFaces = definition.Polygons.Where(polygon => !polygon.OuterContourIndex.HasValue).ToArray();
        var resolved = new List<int>(triangles.Count);
        int index = 0;
        skippedCollapsed = false;
        for (int face = 0; face < outerFaces.Length; face++)
        {
            var outer = outerFaces[face];
            if (outer.VertexIndices.Count < 3) return null;
            var normal = RingNormal(source, outer.VertexIndices);
            if (normal == default) return null;

            var boundary = new Dictionary<(int First, int Second), int>();
            var faceVertices = new HashSet<int>();
            AppendRing(outer.VertexIndices, false);
            foreach (var hole in holes[face])
                AppendRing(hole.VertexIndices, RingNormal(source, hole.VertexIndices).Dot(normal) > 0);
            if (boundary.Count == 0) return null;

            IReadOnlyList<int>? following = null;
            if (face + 1 < outerFaces.Length && !holes.Contains(face + 1))
            {
                var next = outerFaces[face + 1].VertexIndices;
                if (next.Count >= 3 && next.All(faceVertices.Contains)) following = next;
            }

            // Baked triangles follow the source contour order. Close each directed boundary before advancing.
            var matches = new Dictionary<int, int>();
            int faceStart = resolved.Count;
            int savedFaceStart = index;
            Dictionary<(int, int, int), int>? savedNormals = null;
            bool hasReversedTriangle = false;
            List<int>? sharedFacePrefix = null;
            int followingStart = 0;
            while (boundary.Count > 0)
            {
                if (index == triangles.Count) break;
                bool collapsed = IsCollapsedTriangle();
                if (collapsed && !recoverCollapsed)
                {
                    skippedCollapsed = true;
                    index += 3;
                    continue;
                }

                int a = Match(triangles[index]), b = Match(triangles[index + 1]), c = Match(triangles[index + 2]);
                double winding = a >= 0 && b >= 0 && c >= 0 ? TriangleNormal(source[a], source[b], source[c]).Dot(normal) : 0;
                if (collapsed && !(winding > 0))
                {
                    index += 3;
                    continue;
                }
                if (winding < 0)
                {
                    if (RestoreBoundary(resolved, faceStart))
                    {
                        boundary.Clear();
                        break;
                    }
                    hasReversedTriangle = true;
                }
                else if (!(winding > 0)) break;

                if (sharedFacePrefix == null && following != null && winding > 0 && resolved.Count > faceStart &&
                    following.Contains(a) && following.Contains(b) && following.Contains(c))
                {
                    var prefix = resolved.GetRange(faceStart, resolved.Count - faceStart);
                    if (RestoreBoundary(prefix, 0))
                    {
                        sharedFacePrefix = prefix;
                        followingStart = index;
                    }
                }

                AccumulateBoundaryEdge(boundary, a, b);
                AccumulateBoundaryEdge(boundary, b, c);
                AccumulateBoundaryEdge(boundary, c, a);
                resolved.Add(a);
                resolved.Add(b);
                resolved.Add(c);
                index += 3;
            }

            if (boundary.Count > 0 && !RestoreBoundary(resolved, faceStart))
            {
                if (sharedFacePrefix != null)
                {
                    // Leave triangles shared with the following contour for that face's own boundary check.
                    ReplaceFace(sharedFacePrefix);
                    index = followingStart;
                }
                else if (!RestoreTriangularGap(source, normal, boundary, resolved, faceStart, HasSavedEdge))
                    return null;
            }
            if (hasReversedTriangle)
            {
                var repaired = resolved.GetRange(faceStart, resolved.Count - faceStart);
                if (!RepairPlanarTriangleWinding(source, normal, repaired, 0, MatchesSavedPlane))
                {
                    repaired = resolved.GetRange(faceStart, resolved.Count - faceStart);
                    if (!RepairFoldedFans(source, normal, repaired, ReadSavedNormal, SupportsSavedPlane))
                        return null;
                }
                ReplaceFace(repaired);
            }

            void ReplaceFace(List<int> faceTriangles)
            {
                resolved.RemoveRange(faceStart, resolved.Count - faceStart);
                resolved.AddRange(faceTriangles);
            }

            void AppendRing(IReadOnlyList<int> ring, bool reverse)
            {
                for (int i = 0; i < ring.Count; i++)
                {
                    int a = ring[i], b = ring[(i + 1) % ring.Count];
                    faceVertices.Add(a);
                    if (reverse) AccumulateBoundaryEdge(boundary, a, b);
                    else AccumulateBoundaryEdge(boundary, b, a);
                }
            }

            int Match(int vertex)
            {
                if (matches.TryGetValue(vertex, out int match)) return match;
                match = -1;
                var actual = saved.Vertices[vertex];
                foreach (int candidate in faceVertices)
                {
                    var point = placed[candidate];
                    if (!MatchesCoordinate(point.X, actual.X) || !MatchesCoordinate(point.Y, actual.Y) ||
                        !MatchesCoordinate(point.Z, actual.Z))
                        continue;
                    if (match >= 0) return -1;
                    match = candidate;
                }

                matches.Add(vertex, match);
                return match;
            }

            bool RestoreBoundary(List<int> faceTriangles, int start)
            {
                if (RestoreStraightBoundaryVertices(source, normal, boundary, faceTriangles, start) ||
                    RestoreAxisBoundaryVertices(source, normal, boundary, faceTriangles, start))
                    return true;

                // Require the same straight intervals in the source projection and in baked coordinates.
                int projectionAxis = DominantAxis(normal);
                return RestoreAxisBoundaryVertices(source, normal, boundary, faceTriangles, start, projectionAxis, ReadSavedPositions) ||
                    RestoreStraightBoundaryVertices(source, normal, boundary, faceTriangles, start, MatchesSavedCorner);
            }

            bool MatchesSavedCorner(int a, int p, int b)
            {
                var positions = ReadSavedPositions();
                if (positions == null || AxisLine(positions[a], positions[b]) is not { } line ||
                    AxisLine(positions[a], positions[p]) != line ||
                    !IsStrictlyBetween(positions[a], positions[p], positions[b])) return false;

                return HasSavedEdge(a, p) && HasSavedEdge(p, b);
            }

            bool HasSavedEdge(int a, int b)
            {
                foreach (var edge in saved.FirstEdges.Concat(saved.SecondEdges))
                {
                    int x = Match(edge.FirstVertexIndex), y = Match(edge.SecondVertexIndex);
                    if ((x == a && y == b) || (x == b && y == a)) return true;
                }
                return false;
            }

            Dictionary<int, ModelVector3D>? ReadSavedPositions()
            {
                var endpoints = new HashSet<int>();
                foreach (var (a, b) in boundary.Keys)
                {
                    endpoints.Add(a);
                    endpoints.Add(b);
                }

                var positions = new Dictionary<int, ModelVector3D>();
                for (int vertex = 0; vertex < saved.Vertices.Count; vertex++)
                {
                    int matched = Match(vertex);
                    if (!endpoints.Contains(matched)) continue;
                    var point = saved.Vertices[vertex];
                    if (!positions.TryAdd(matched, point) && positions[matched] != point) return null;
                }
                return positions.Count == endpoints.Count ? positions : null;
            }

            int ReadSavedNormal(int a, int b, int c)
            {
                if (savedNormals == null)
                {
                    savedNormals = [];
                    for (int offset = savedFaceStart; offset < index; offset += 3)
                    {
                        var first = saved.Corners[saved.TriangleCornerIndices[offset]];
                        var second = saved.Corners[saved.TriangleCornerIndices[offset + 1]];
                        var third = saved.Corners[saved.TriangleCornerIndices[offset + 2]];
                        int x = Match(first.VertexIndex), y = Match(second.VertexIndex), z = Match(third.VertexIndex);
                        if (x < 0 || y < 0 || z < 0) continue;
                        var key = TriangleKey(x, y, z);
                        int normalIndex = first.NormalIndex == second.NormalIndex && first.NormalIndex == third.NormalIndex
                            ? first.NormalIndex : -1;
                        if (!savedNormals.TryAdd(key, normalIndex)) savedNormals[key] = -1;
                    }
                }

                return savedNormals.GetValueOrDefault(TriangleKey(a, b, c), -1);
            }

            bool MatchesSavedPlane(int a, int b, int c, int d)
            {
                int shared = ReadSavedNormal(a, b, c);
                return shared >= 0 && ReadSavedNormal(b, a, d) == shared &&
                    SupportsSavedPlane(shared, [source[a], source[b], source[c], source[d]],
                        [TriangleNormal(source[a], source[d], source[c]), TriangleNormal(source[d], source[b], source[c])]);
            }

            bool SupportsSavedPlane(int shared, ModelVector3D[] points, ModelVector3D[] orientations)
            {
                var stored = saved.Normals[shared];
                if (stored == default) return false;
                if (SupportsPlane(stored)) return true;
                if (!TryRoundingCell(stored.X, out var xRange) || !TryRoundingCell(stored.Y, out var yRange) ||
                    !TryRoundingCell(stored.Z, out var zRange)) return false;

                // Test directions just inside the stored normal's rounding cell.
                for (int corner = 0; corner < 8; corner++)
                {
                    var direction = new ModelVector3D(
                        (corner & 1) == 0 ? Math.BitIncrement(xRange.Lower) : Math.BitDecrement(xRange.Upper),
                        (corner & 2) == 0 ? Math.BitIncrement(yRange.Lower) : Math.BitDecrement(yRange.Upper),
                        (corner & 4) == 0 ? Math.BitIncrement(zRange.Lower) : Math.BitDecrement(zRange.Upper));
                    if (SupportsPlane(direction)) return true;
                }
                return false;

                bool SupportsPlane(ModelVector3D direction)
                {
                    var local = new ModelVector3D(instance.AxisX.Dot(direction), instance.AxisY.Dot(direction), instance.AxisZ.Dot(direction));
                    return orientations.All(cross => cross.Dot(local) > 0) && FitsRoundedPlane(local, points);
                }
            }
        }

        while (index < triangles.Count && IsCollapsedTriangle()) index += 3;
        return index == triangles.Count ? resolved : null;

        bool IsCollapsedTriangle() => TriangleNormal(saved.Vertices[triangles[index]],
            saved.Vertices[triangles[index + 1]], saved.Vertices[triangles[index + 2]]) == default;
    }

    private static bool RepairPlanarTriangleWinding(IReadOnlyList<ModelVector3D> vertices, ModelVector3D normal,
        List<int> triangles, int faceStart, Func<int, int, int, int, bool> matchesSavedPlane)
    {
        var edges = new Dictionary<(int From, int To), int>();
        for (int start = faceStart; start < triangles.Count; start += 3)
        {
            for (int i = 0; i < 3; i++)
            {
                var edge = (triangles[start + i], triangles[start + (i + 1) % 3]);
                int opposite = start + (i + 2) % 3;
                if (!edges.TryAdd(edge, opposite)) edges[edge] = -1;
            }
        }

        var repaired = new HashSet<int>();
        for (int start = faceStart; start < triangles.Count; start += 3)
        {
            if (Winding(triangles[start], triangles[start + 1], triangles[start + 2]) > 0) continue;
            (int A, int B, int C, int D, int Neighbor)? replacement = null;
            for (int i = 0; i < 3; i++)
            {
                int a = triangles[start + i], b = triangles[start + (i + 1) % 3], c = triangles[start + (i + 2) % 3];
                if (edges.GetValueOrDefault((a, b), -1) < 0 ||
                    !edges.TryGetValue((b, a), out int opposite) || opposite < 0)
                    continue;
                int neighbor = opposite - opposite % 3;
                if (neighbor == start || repaired.Contains(neighbor)) continue;
                int d = triangles[opposite];
                if (edges.ContainsKey((c, d)) || edges.ContainsKey((d, c)) ||
                    !(Winding(b, a, d) > 0) || !(Winding(a, d, c) > 0) || !(Winding(d, b, c) > 0) ||
                    (!OnSameCoordinatePlane(vertices[a], vertices[b], vertices[c], vertices[d]) &&
                        !matchesSavedPlane(a, b, c, d)))
                    continue;
                if (replacement.HasValue) return false;
                replacement = (a, b, c, d, neighbor);
            }

            if (replacement is not { } flip) return false;
            var (first, second, third, fourth, adjacent) = flip;

            // Flip the shared diagonal of a folded pair while retaining its directed boundary and UV vertices.
            triangles[start] = first;
            triangles[start + 1] = fourth;
            triangles[start + 2] = third;
            triangles[adjacent] = fourth;
            triangles[adjacent + 1] = second;
            triangles[adjacent + 2] = third;
            edges.Add((third, fourth), -1);
            edges.Add((fourth, third), -1);
            repaired.Add(start);
            repaired.Add(adjacent);
        }

        return true;

        double Winding(int a, int b, int c) => TriangleNormal(vertices[a], vertices[b], vertices[c]).Dot(normal);
    }

    private static bool OnSameCoordinatePlane(ModelVector3D a, ModelVector3D b, ModelVector3D c, ModelVector3D d) =>
        (a.X == b.X && a.X == c.X && a.X == d.X) ||
        (a.Y == b.Y && a.Y == c.Y && a.Y == d.Y) ||
        (a.Z == b.Z && a.Z == c.Z && a.Z == d.Z);

    private static (int, int, int) TriangleKey(int a, int b, int c)
    {
        if (a <= b && a <= c) return (a, b, c);
        return b <= c ? (b, c, a) : (c, a, b);
    }

    private static bool FitsRoundedPlane(ModelVector3D normal, ReadOnlySpan<ModelVector3D> vertices)
    {
        // A common plane offset must lie in the projection of every single-precision rounding cell.
        double lower = double.NegativeInfinity, upper = double.PositiveInfinity;
        var origin = vertices[0];
        foreach (var point in vertices)
        {
            if (!ProjectRoundingCell(point.X, normal.X, out var x) ||
                !ProjectRoundingCell(point.Y, normal.Y, out var y) ||
                !ProjectRoundingCell(point.Z, normal.Z, out var z)) return false;
            double center = new ModelVector3D(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z).Dot(normal);
            lower = Math.Max(lower, center + x.Lower + y.Lower + z.Lower);
            upper = Math.Min(upper, center + x.Upper + y.Upper + z.Upper);
        }
        return lower < upper;

        static bool ProjectRoundingCell(double value, double normal, out (double Lower, double Upper) interval)
        {
            interval = default;
            if (!TryRoundingCell(value, out var cell)) return false;
            double left = (cell.Lower - value) * normal, right = (cell.Upper - value) * normal;
            interval = (Math.Min(left, right), Math.Max(left, right));
            return true;
        }
    }

    private static bool TryRoundingCell(double value, out (double Lower, double Upper) cell)
    {
        cell = default;
        float rounded = (float)value, before = MathF.BitDecrement(rounded), after = MathF.BitIncrement(rounded);
        if (value != rounded || !float.IsFinite(before) || !float.IsFinite(after)) return false;
        cell = ((before + value) / 2, (after + value) / 2);
        return true;
    }

    private static bool RestoreAxisBoundaryVertices(IReadOnlyList<ModelVector3D> vertices, ModelVector3D normal,
        Dictionary<(int First, int Second), int> remaining, List<int> triangles, int faceStart,
        int projectionAxis = -1, Func<Dictionary<int, ModelVector3D>?>? readSavedPositions = null)
    {
        if (remaining.Count < 4) return false;
        var lines = BalancedAxisIntervals(remaining, Position, out var directed);
        if (lines == null) return false;
        Dictionary<int, ModelVector3D>? savedPositions = null;
        if (readSavedPositions != null)
        {
            savedPositions = readSavedPositions();
            if (savedPositions == null || BalancedAxisIntervals(remaining, vertex => savedPositions[vertex], out _) == null)
                return false;
        }

        var nodes = new Dictionary<(int Axis, double First, double Second), int[]>();
        var positions = new Dictionary<((int Axis, double First, double Second) Line, int Vertex), int>();
        var requiredVertices = new HashSet<int>();
        foreach (var (line, endpoints) in lines)
        {
            int[] ordered = endpoints.Keys.OrderBy(index => Coordinate(Position(index), line.Axis)).ToArray();
            for (int i = 0; i < ordered.Length; i++)
            {
                if (i > 0 && Coordinate(Position(ordered[i - 1]), line.Axis) == Coordinate(Position(ordered[i]), line.Axis))
                    return false;
                positions.Add((line, ordered[i]), i);
                requiredVertices.Add(ordered[i]);
            }
            nodes.Add(line, ordered);
        }

        var occurrences = new Dictionary<(int From, int To), int>();
        for (int start = faceStart; start < triangles.Count; start += 3)
        {
            for (int i = 0; i < 3; i++)
            {
                int a = triangles[start + i], b = triangles[start + (i + 1) % 3];
                if (directed.ContainsKey((a, b)) || directed.ContainsKey((b, a)))
                    occurrences[(a, b)] = occurrences.GetValueOrDefault((a, b)) + 1;
            }
        }

        var output = new List<int>();
        for (int start = faceStart; start < triangles.Count; start += 3)
        {
            var pieces = new List<(int A, int B, int C)> { (triangles[start], triangles[start + 1], triangles[start + 2]) };
            for (int i = 0; i < 3; i++)
            {
                int a = triangles[start + i], b = triangles[start + (i + 1) % 3];
                if (!directed.TryGetValue((a, b), out var line) || occurrences[(a, b)] != 1 ||
                    occurrences.ContainsKey((b, a))) continue;
                var ordered = nodes[line];
                int from = positions[(line, a)], to = positions[(line, b)];
                if (Math.Abs(from - to) < 2) continue;
                var savedLine = savedPositions == null ? null : AxisLine(savedPositions[a], savedPositions[b]);
                if (savedPositions != null && savedLine == null) return false;
                int owner = pieces.FindIndex(triangle => Opposite(triangle, a, b) >= 0);
                if (owner < 0) return false;
                int opposite = Opposite(pieces[owner], a, b);
                var replacement = new List<(int A, int B, int C)>();
                int step = Math.Sign(to - from);
                for (int k = from; k != to; k += step)
                {
                    int x = ordered[k], y = ordered[k + step];
                    var cross = TriangleNormal(vertices[x], vertices[y], vertices[opposite]);
                    if (!(cross.Dot(normal) > 0) || (projectionAxis >= 0 &&
                        !(Coordinate(cross, projectionAxis) * Coordinate(normal, projectionAxis) > 0)))
                        return false;
                    if (savedPositions != null && savedLine is { } witness)
                    {
                        var first = savedPositions[x];
                        var second = savedPositions[y];
                        bool forward = Coordinate(savedPositions[a], witness.Axis) < Coordinate(savedPositions[b], witness.Axis);
                        if (AxisLine(first, second) != witness ||
                            (Coordinate(first, witness.Axis) < Coordinate(second, witness.Axis)) != forward)
                            return false;
                    }
                    replacement.Add((x, y, opposite));
                }
                pieces.RemoveAt(owner);
                pieces.InsertRange(owner, replacement);
            }
            foreach (var (a, b, c) in pieces)
            {
                output.Add(a);
                output.Add(b);
                output.Add(c);
                requiredVertices.Remove(a);
                requiredVertices.Remove(b);
                requiredVertices.Remove(c);
            }
        }
        if (output.Count <= triangles.Count - faceStart || requiredVertices.Count > 0) return false;
        triangles.RemoveRange(faceStart, triangles.Count - faceStart);
        triangles.AddRange(output);
        return true;

        ModelVector3D Position(int vertex)
        {
            var point = vertices[vertex];
            return projectionAxis switch
            {
                0 => new(0, point.Y, point.Z),
                1 => new(point.X, 0, point.Z),
                2 => new(point.X, point.Y, 0),
                _ => point,
            };
        }

        static int Opposite((int A, int B, int C) triangle, int a, int b)
        {
            var (x, y, z) = triangle;
            if (x == a && y == b) return z;
            if (y == a && z == b) return x;
            return z == a && x == b ? y : -1;
        }
    }

    private static Dictionary<(int Axis, double First, double Second), Dictionary<int, int>>? BalancedAxisIntervals(
        Dictionary<(int First, int Second), int> remaining, Func<int, ModelVector3D> position,
        out Dictionary<(int From, int To), (int Axis, double First, double Second)> directed)
    {
        var lines = new Dictionary<(int Axis, double First, double Second), Dictionary<int, int>>();
        directed = [];
        foreach (var ((a, b), count) in remaining)
        {
            if (AxisLine(position(a), position(b)) is not { } line) return null;
            if (!lines.TryGetValue(line, out var endpoints)) lines.Add(line, endpoints = []);
            endpoints[a] = endpoints.GetValueOrDefault(a) + count;
            endpoints[b] = endpoints.GetValueOrDefault(b) - count;
            directed.Add(count > 0 ? (a, b) : (b, a), line);
        }

        // Zero endpoint balance on each line proves that the directed intervals cancel after subdivision.
        return lines.Values.Any(endpoints => endpoints.Values.Any(count => count != 0)) ? null : lines;
    }

    private static (int Axis, double First, double Second)? AxisLine(ModelVector3D a, ModelVector3D b)
    {
        if (a.Y == b.Y && a.Z == b.Z && a.X != b.X) return (0, a.Y, a.Z);
        if (a.X == b.X && a.Z == b.Z && a.Y != b.Y) return (1, a.X, a.Z);
        if (a.X == b.X && a.Y == b.Y && a.Z != b.Z) return (2, a.X, a.Y);
        return null;
    }

    private static double Coordinate(ModelVector3D point, int axis) => axis switch
    {
        0 => point.X,
        1 => point.Y,
        _ => point.Z,
    };

    private static int DominantAxis(ModelVector3D normal)
    {
        double x = Math.Abs(normal.X), y = Math.Abs(normal.Y), z = Math.Abs(normal.Z);
        return x >= y && x >= z ? 0 : y >= z ? 1 : 2;
    }

    private static bool RestoreStraightBoundaryVertices(IReadOnlyList<ModelVector3D> vertices, ModelVector3D normal,
        Dictionary<(int First, int Second), int> remaining, List<int> triangles, int faceStart,
        Func<int, int, int, bool>? matchesSavedCorner = null)
    {
        if (remaining.Count < 3) return false;
        var following = new Dictionary<int, int>();
        foreach (var ((a, b), count) in remaining)
        {
            if (count is not (1 or -1) || !following.TryAdd(count > 0 ? a : b, count > 0 ? b : a))
                return false;
        }

        // The residual must be a single chord and the omitted chain in the opposite direction.
        int first = following.Keys.First(), current = first, chord = 0;
        var cycle = new List<int>(remaining.Count);
        double longest = 0;
        do
        {
            if (!following.Remove(current, out int next)) return false;
            var delta = Difference(vertices[next], vertices[current]);
            double length = delta.Dot(delta);
            if (length > longest)
            {
                longest = length;
                chord = cycle.Count;
            }
            cycle.Add(current);
            current = next;
        } while (current != first);
        if (following.Count > 0 || !(longest > 0)) return false;

        var chain = new int[cycle.Count];
        for (int i = 0; i < chain.Length; i++)
            chain[i] = cycle[(chord + cycle.Count - i) % cycle.Count];
        int start = chain[0], end = chain[^1];
        var direction = Difference(vertices[end], vertices[start]);
        if (chain.Length > 3 &&
            (direction.X != 0 ? 1 : 0) + (direction.Y != 0 ? 1 : 0) + (direction.Z != 0 ? 1 : 0) != 1)
            return false;
        int projectionAxis = -1;
        for (int i = 1; i < chain.Length - 1; i++)
        {
            var point = vertices[chain[i]];
            if (!IsStrictlyBetween(vertices[chain[i - 1]], point, vertices[end]))
            {
                if (chain.Length != 3 || matchesSavedCorner == null || !matchesSavedCorner(start, chain[i], end))
                    return false;
                projectionAxis = DominantAxis(normal);
            }
            if (chain.Length > 3 && ((direction.X == 0 && point.X != vertices[start].X) ||
                (direction.Y == 0 && point.Y != vertices[start].Y) ||
                (direction.Z == 0 && point.Z != vertices[start].Z))) return false;
        }

        int triangle = -1, opposite = -1;
        for (int i = faceStart; i < triangles.Count; i += 3)
        {
            for (int j = 0; j < 3; j++)
            {
                int a = triangles[i + j], b = triangles[i + (j + 1) % 3];
                if (a == end && b == start) return false;
                if (a != start || b != end) continue;
                if (triangle >= 0) return false;
                triangle = i;
                opposite = triangles[i + (j + 2) % 3];
            }
        }
        if (triangle < 0) return false;

        var replacement = new List<int>();
        for (int i = 1; i < chain.Length; i++)
        {
            int a = chain[i - 1], b = chain[i];
            var cross = TriangleNormal(vertices[a], vertices[b], vertices[opposite]);
            if (!(cross.Dot(normal) > 0) || (projectionAxis >= 0 &&
                !(Coordinate(cross, projectionAxis) * Coordinate(normal, projectionAxis) > 0)))
                return false;
            replacement.Add(a);
            replacement.Add(b);
            replacement.Add(opposite);
        }

        // The chain cancels the residual edges and retains the original UV at each source vertex.
        triangles.RemoveRange(triangle, 3);
        triangles.InsertRange(triangle, replacement);
        return true;

        static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    }

    private static bool IsStrictlyBetween(ModelVector3D start, ModelVector3D point, ModelVector3D end)
    {
        var axis = new ModelVector3D(end.X - start.X, end.Y - start.Y, end.Z - start.Z);
        var fromStart = new ModelVector3D(point.X - start.X, point.Y - start.Y, point.Z - start.Z);
        var fromEnd = new ModelVector3D(point.X - end.X, point.Y - end.Y, point.Z - end.Z);
        return axis.Cross(fromStart) == default && axis.Dot(fromStart) > 0 && axis.Dot(fromEnd) < 0;
    }

    private static void AccumulateBoundaryEdge(Dictionary<(int First, int Second), int> boundary, int a, int b)
    {
        if (a == b) return;
        var edge = a < b ? (a, b) : (b, a);
        int count = boundary.GetValueOrDefault(edge) + (a < b ? 1 : -1);
        if (count == 0) boundary.Remove(edge);
        else boundary[edge] = count;
    }

    private static ModelVector3D RingNormal(IReadOnlyList<ModelVector3D> vertices, IReadOnlyList<int> ring)
    {
        if (ring.Count < 3) return default;
        ModelVector3D normal = default, origin = vertices[ring[0]];
        for (int i = 1; i + 1 < ring.Count; i++)
        {
            var triangle = TriangleNormal(origin, vertices[ring[i]], vertices[ring[i + 1]]);
            normal = new(normal.X + triangle.X, normal.Y + triangle.Y, normal.Z + triangle.Z);
        }
        return normal;
    }
}
