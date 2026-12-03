namespace TdbIO.Internal;

internal static class ProfileCatalogOutlines
{
    private const int FixedOutlineFamily = 998;
    private const int PointNumberOffset = 28;
    private const int PointsPerLoop = 1000;

    internal static Dictionary<string, ProfileCatalogOutline> Index(ProfileCatalogSection section,
        IEnumerable<ProfileCatalogDefinition> definitions, IReadOnlyDictionary<string, ProfileCatalogDimensions> dimensions)
    {
        var outlines = new Dictionary<string, ProfileCatalogOutline>(StringComparer.Ordinal);
        if (section.RowCount == 0) return outlines;
        var names = definitions.GroupBy(definition => definition.Name, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .Select(group => group.Single())
            .Where(definition => definition is { FamilyCode: FixedOutlineFamily, ShapeCode: > 0 } &&
                dimensions.ContainsKey(definition.Name)).ToArray();
        if (names.Length == 0) return outlines;

        var needed = names.Select(definition => definition.ShapeCode).ToHashSet();
        var rows = new Dictionary<int, List<ReadOnlyMemory<byte>>>();
        int stride = section.RowSize + 1;
        for (int index = 0; index < section.RowCount; index++)
        {
            ReadOnlyMemory<byte> row = section.EncodedRows.Slice(index * stride + 1, section.RowSize);
            int shape = Bytes.I32(row.Span, 0);
            if (!needed.Contains(shape)) continue;
            if (!rows.TryGetValue(shape, out var points)) rows.Add(shape, points = []);
            points.Add(row);
        }

        foreach (var definition in names)
        {
            if (rows.TryGetValue(definition.ShapeCode, out var points) &&
                Read(points, dimensions[definition.Name]) is { } outline)
                outlines.Add(definition.Name, outline);
        }
        return outlines;
    }

    internal static ProfileCatalogOutline? Resolve(ModelPart part, ProfileCatalogDocument? catalog)
    {
        if (part.CatalogOutlineDepthMode is not int depth || part.LocalFrame is not { } frame ||
            part.StartPoint is not { } start || catalog is null || !catalog.TryGetOutline(part.Profile, out var outline))
            return null;

        ModelVector3D x = frame.Axes.FirstDirection, y = frame.Axes.SecondDirection;
        var z = new ModelVector3D(x.Y * y.Z - x.Z * y.Y, x.Z * y.X - x.X * y.Z, x.X * y.Y - x.Y * y.X);
        double lengthY = double.Hypot(double.Hypot(y.X, y.Y), y.Z);
        double lengthZ = double.Hypot(double.Hypot(z.X, z.Y), z.Z);
        if (!(lengthY > 0 && lengthZ > 0 && double.IsFinite(lengthY) && double.IsFinite(lengthZ)))
            return null;

        // K10 already includes the half-height and any half-width shift from K13.
        double h = outline.Dimensions.Height / (2 * lengthY);
        double w = depth * outline.Dimensions.Width / (2 * lengthZ);
        double dx = frame.Origin.X - start.X - y.X * h - z.X * w;
        double dy = frame.Origin.Y - start.Y - y.Y * h - z.Y * w;
        double dz = frame.Origin.Z - start.Z - y.Z * h - z.Z * w;
        return double.Hypot(double.Hypot(dx, dy), dz) <= 0.001 ? outline : null;
    }

    internal static ModelCatalogOutlineMemberGeometry? ResolveMember(ModelPart part, ProfileCatalogDocument? catalog)
    {
        if (Resolve(part, catalog) is not { } outline || part.LocalFrame is not { } local ||
            StraightMemberFrameReader.ReadReferenceFrame(part) is not { } frame)
            return null;

        var origin = new ModelVector3D(local.Origin.X, local.Origin.Y, local.Origin.Z);
        var end = new ModelVector3D(origin.X + (frame.End.X - frame.Start.X),
            origin.Y + (frame.End.Y - frame.Start.Y), origin.Z + (frame.End.Z - frame.Start.Z));

        // The section catalogue measures positive Y toward the saved K10 height direction.
        var sectionY = new ModelVector3D(-frame.HeightAxis.X, -frame.HeightAxis.Y, -frame.HeightAxis.Z);
        return new(outline, origin, end, frame.Axis, frame.WidthAxis, sectionY);
    }

    private static ProfileCatalogOutline? Read(List<ReadOnlyMemory<byte>> rows, ProfileCatalogDimensions dimensions)
    {
        ReadOnlySpan<byte> sectionName = rows[0].Span[4..PointNumberOffset];
        rows.Sort((left, right) => Bytes.I32(left.Span, PointNumberOffset).CompareTo(Bytes.I32(right.Span, PointNumberOffset)));
        var loops = new List<List<SectionPoint>> { new() };
        foreach (var row in rows)
        {
            ReadOnlySpan<byte> body = row.Span;
            if (!body[4..PointNumberOffset].SequenceEqual(sectionName)) return null;
            int number = Bytes.I32(body, PointNumberOffset);
            int loop = Math.DivRem(number, PointsPerLoop, out int position);
            if (loop == loops.Count && position == 1) loops.Add([]);
            if (loop != loops.Count - 1 || position != loops[^1].Count + 1) return null;

            float x = Bytes.F32(body, 32), y = Bytes.F32(body, 36);
            float a = Bytes.F32(body, 44), b = Bytes.F32(body, 48);
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(a) || !float.IsFinite(b)) return null;
            loops[^1].Add(new(new(x, y), Bytes.I32(body, 40), a, b));
        }

        if (loops[0].Count < 3 || loops[0].Any(point => point is not { Code: 0, A: 0, B: 0 })) return null;
        ProfileCatalogPoint[] boundary = loops[0].Select(point => point.Position).ToArray();
        const double dimensionTolerance = 0.001;
        if (boundary.Distinct().Count() != boundary.Length ||
            Math.Abs(boundary.Max(p => p.X) - boundary.Min(p => p.X) - dimensions.Width) > dimensionTolerance ||
            Math.Abs(boundary.Max(p => p.Y) - boundary.Min(p => p.Y) - dimensions.Height) > dimensionTolerance)
            return null;

        var holes = new ProfileCatalogCircle[loops.Count - 1];
        for (int i = 0; i < holes.Length; i++)
        {
            if (ReadCircle(loops[i + 1]) is not { } circle) return null;
            holes[i] = circle;
        }
        return new(dimensions, boundary, holes);
    }

    private static ProfileCatalogCircle? ReadCircle(List<SectionPoint> points)
    {
        if (points.Count != 4) return null;
        double radius = points[0].A;
        if (!(radius > 0) || points.Any(point => point.Code != 20 || point.A != radius || point.B != radius))
            return null;

        var a = points[0].Position;
        var b = points[1].Position;
        var c = points[2].Position;
        var d = points[3].Position;
        double diameter = 2 * radius;
        if (Math.Abs(a.X - c.X) != diameter || Math.Abs(a.Y - c.Y) != diameter ||
            !((a.X == b.X && c.X == d.X && a.Y == d.Y && c.Y == b.Y) ||
              (a.X == d.X && c.X == b.X && a.Y == b.Y && c.Y == d.Y)))
            return null;
        return new(new((a.X + c.X) / 2, (a.Y + c.Y) / 2), radius);
    }

    private readonly record struct SectionPoint(ProfileCatalogPoint Position, int Code, double A, double B);
}
