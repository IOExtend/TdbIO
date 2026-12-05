namespace TdbIO.Internal;

internal static class SectionEndFittingReader
{
    private const double PositionTolerance = 1e-6;
    private const double DirectionTolerance = 1e-8;
    private const double MinimumLength = 0.001;

    internal static ModelEndFittings? Read(ModelPart part)
    {
        if (StraightMemberFrameReader.ReadReferenceFrame(part) is not { } frame)
            return null;
        return Assign(part, frame);
    }

    internal static ModelEndFittings? Assign(ModelPart part, StraightMemberFrameReader.PlacedFrame frame)
    {
        double middle = Difference(frame.End, frame.Start).Dot(frame.Axis) / 2;
        EndFitting first = default, last = default;
        foreach (var operation in part.PlaneOperations)
        {
            if (!operation.IsFitting) continue;
            double projection = operation.Normal.Dot(frame.Axis);
            if (Math.Abs(projection) <= DirectionTolerance) continue;
            double station = Difference(operation.Origin, frame.Start).Dot(operation.Normal) / projection;
            if (!double.IsFinite(station) || Math.Abs(station - middle) <= PositionTolerance)
                return null;
            if (station < middle) first = first.Add(operation);
            else last = last.Add(operation);
        }

        return new(first.Resolved, last.Resolved);
    }

    internal static ModelStraightSectionFit? ReadStraightSection(ModelPart part, IReadOnlyList<ModelVector3D> vertices)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        if (vertices.Count == 0 || StraightMemberFrameReader.ReadReferenceFrame(part) is not { } frame ||
            Assign(part, frame) is not { } fittings || fittings is { Start: null, End: null })
            return null;

        var axis = frame.Axis;
        var stations = new double[vertices.Count];
        double first = double.PositiveInfinity, last = double.NegativeInfinity;
        for (int i = 0; i < stations.Length; i++)
        {
            double station = Difference(vertices[i], frame.Start).Dot(axis);
            if (!double.IsFinite(station)) return null;
            stations[i] = station;
            first = Math.Min(first, station);
            last = Math.Max(last, station);
        }
        if (!(last - first >= MinimumLength)) return null;

        var firstNormal = ForwardNormal(fittings.Start, axis);
        var lastNormal = ForwardNormal(fittings.End, axis);
        var displacements = new ModelStraightSectionDisplacement[stations.Length];
        bool moved = false;
        for (int i = 0; i < stations.Length; i++)
        {
            double station = stations[i];
            bool atStart = Math.Abs(station - first) <= PositionTolerance;
            if (!atStart && Math.Abs(station - last) > PositionTolerance) return null;

            var point = vertices[i];
            double a = AlongAxis(fittings.Start, firstNormal, point, axis, first - station);
            double b = AlongAxis(fittings.End, lastNormal, point, axis, last - station);
            // The least separation of the fitted planes over a polygon is attained at a corner.
            if (!double.IsFinite(a) || !double.IsFinite(b) || !(b - a >= MinimumLength))
                return null;

            double shift = atStart ? (fittings.Start is null ? 0 : a) : (fittings.End is null ? 0 : b);
            if (!IsFinite(At(point, axis, shift))) return null;
            displacements[i] = new(shift, atStart);
            moved |= Math.Abs(shift) > PositionTolerance;
        }

        return moved
            ? new(axis, fittings.Start is null ? null : Negate(firstNormal), fittings.End is null ? null : lastNormal,
                Array.AsReadOnly(displacements))
            : null;
    }

    internal static ModelFittedRectangularMemberGeometry? ReadRectangle(ModelPart part)
    {
        if (!part.PlaneOperations.Any(operation => operation.IsFitting) ||
            Read(part) is not { } fittings || fittings is { Start: null, End: null } ||
            StraightMemberFrameReader.ReadRectangle(part) is not { } member)
            return null;

        double width = member.Section.Width / 2, height = member.Section.Height / 2;
        if (!(width > 0 && height > 0 && double.IsFinite(width) && double.IsFinite(height)))
            return null;

        var axis = member.Axis;
        var firstNormal = ForwardNormal(fittings.Start, axis);
        var lastNormal = ForwardNormal(fittings.End, axis);
        double stockLength = Difference(member.EndCenter, member.StartCenter).Dot(axis);
        var near = new ModelVector3D[4];
        var far = new ModelVector3D[4];
        ReadOnlySpan<(double X, double Y)> corners = [(-width, -height), (width, -height), (width, height), (-width, height)];
        bool moved = false;
        // The separation of the end planes is affine across the section.
        for (int i = 0; i < corners.Length; i++)
        {
            var (x, y) = corners[i];
            var start = Corner(member.StartCenter, x, y);
            var end = Corner(member.EndCenter, x, y);
            double a = AlongAxis(fittings.Start, firstNormal, start, axis);
            double b = AlongAxis(fittings.End, lastNormal, end, axis);
            if (!double.IsFinite(a) || !double.IsFinite(b) || !(stockLength + b - a >= MinimumLength))
                return null;

            near[i] = At(start, axis, a);
            far[i] = At(end, axis, b);
            if (!IsFinite(near[i]) || !IsFinite(far[i])) return null;
            moved |= Math.Max(Math.Abs(a), Math.Abs(b)) > PositionTolerance;
        }

        return moved ? new(axis, Array.AsReadOnly(near), Array.AsReadOnly(far), Negate(firstNormal), lastNormal) : null;

        ModelVector3D Corner(ModelVector3D center, double x, double y) =>
            At(At(center, member.WidthAxis, x), member.HeightAxis, y);
    }

    internal static ModelFittedTaperedSectionGeometry? ReadTaperedI(ModelPart part)
    {
        if (StraightMemberFrameReader.ReadTaperedI(part) is not { } member || Read(part) is not { } fittings)
            return null;

        var axis = member.Axis;
        var first = fittings.Start;
        var last = fittings.End;
        var firstNormal = ForwardNormal(first, axis);
        var lastNormal = ForwardNormal(last, axis);
        if (first is null && last is null)
            return new(axis, member.StartContour, member.EndContour, Negate(firstNormal), lastNormal);

        var reference = Difference(member.EndReference, member.StartReference);
        double length = double.Hypot(double.Hypot(reference.X, reference.Y), reference.Z);
        var near = new ModelVector3D[member.StartContour.Count];
        var far = new ModelVector3D[member.EndContour.Count];
        // Extend or trim the original loft along its corresponding edges.
        for (int i = 0; i < near.Length; i++)
        {
            var start = member.StartContour[i];
            var end = member.EndContour[i];
            var edge = Difference(end, start);
            double a = first is null ? 0 : Intersection(first.Origin, firstNormal, start, edge);
            double b = last is null ? 1 : Intersection(last.Origin, lastNormal, start, edge);
            if (!double.IsFinite(a) || !double.IsFinite(b) || !((b - a) * length >= MinimumLength))
                return null;

            near[i] = first is null ? start : At(start, edge, a);
            far[i] = last is null ? end : At(start, edge, b);
            if (!IsFinite(near[i]) || !IsFinite(far[i])) return null;
        }

        return new(axis, Array.AsReadOnly(near), Array.AsReadOnly(far), Negate(firstNormal), lastNormal);

        static double Intersection(ModelVector3D origin, ModelVector3D normal, ModelVector3D start, ModelVector3D edge)
        {
            double advance = edge.Dot(normal);
            double edgeLength = double.Hypot(double.Hypot(edge.X, edge.Y), edge.Z);
            return advance > DirectionTolerance * edgeLength
                ? Difference(origin, start).Dot(normal) / advance
                : double.NaN;
        }
    }

    internal static ModelFittedRoundMemberGeometry? ReadRound(ModelPart part, ProfileCatalogDocument? catalog)
    {
        if (!part.PlaneOperations.Any(operation => operation.IsFitting) ||
            Read(part) is not { } fittings || fittings is { Start: null, End: null } ||
            StraightMemberFrameReader.ReadRound(part, catalog) is not { } member)
            return null;

        var axis = member.Axis;
        var first = End(fittings.Start, member.StartCenter, atStart: true);
        var last = End(fittings.End, member.EndCenter, atStart: false);
        double radius = member.Section.OuterDiameter / 2;
        double centerLength = Difference(last.Geometry.Center, first.Geometry.Center).Dot(axis);
        // The least separation on a circle is the center separation minus the radius times the slope difference.
        double spread = radius * double.Hypot(last.WidthSlope - first.WidthSlope, last.HeightSlope - first.HeightSlope);
        if (!(centerLength - spread >= MinimumLength) || !IsFinite(first.Geometry.Center) || !IsFinite(last.Geometry.Center))
            return null;

        double startMove = Math.Abs(first.Shift) + radius * double.Hypot(first.WidthSlope, first.HeightSlope);
        double endMove = Math.Abs(last.Shift) + radius * double.Hypot(last.WidthSlope, last.HeightSlope);
        if (!double.IsFinite(startMove) || !double.IsFinite(endMove)) return null;
        return Math.Max(startMove, endMove) > PositionTolerance ? new(member, first.Geometry, last.Geometry) : null;

        (ModelRoundEndGeometry Geometry, double Shift, double WidthSlope, double HeightSlope)
            End(ModelPlaneOperation? fitting, ModelVector3D center, bool atStart)
        {
            var width = member.WidthAxis;
            var height = member.HeightAxis;
            var normal = ForwardNormal(fitting, axis);
            var outward = atStart ? Negate(normal) : normal;
            if (fitting is null) return (new(center, width, height, outward), 0, 0, 0);

            double projection = normal.Dot(axis);
            double shift = Difference(fitting.Origin, center).Dot(normal) / projection;
            double w = -normal.Dot(width) / projection;
            double h = -normal.Dot(height) / projection;
            return (new(At(center, axis, shift), At(width, axis, w), At(height, axis, h), outward), shift, w, h);
        }
    }

    private static ModelVector3D At(ModelVector3D start, ModelVector3D direction, double t) =>
        new(start.X + direction.X * t, start.Y + direction.Y * t, start.Z + direction.Z * t);

    private static double AlongAxis(ModelPlaneOperation? fitting, ModelVector3D normal, ModelVector3D point,
        ModelVector3D axis, double whenAbsent = 0) =>
        fitting is null ? whenAbsent : Difference(fitting.Origin, point).Dot(normal) / axis.Dot(normal);

    private static ModelVector3D ForwardNormal(ModelPlaneOperation? fitting, ModelVector3D axis)
    {
        if (fitting is null) return axis;
        return fitting.Normal.Dot(axis) > 0 ? fitting.Normal : Negate(fitting.Normal);
    }

    private static ModelVector3D Negate(ModelVector3D normal) => new(-normal.X, -normal.Y, -normal.Z);

    private static bool IsFinite(ModelVector3D point) =>
        double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z);

    private static bool Coincides(ModelPlaneOperation first, ModelPlaneOperation second)
    {
        const double planeAngleTolerance = 1e-10;
        var cross = first.Normal.Cross(second.Normal);
        var offset = Difference(first.Origin, second.Origin);
        return cross.Dot(cross) <= planeAngleTolerance * planeAngleTolerance &&
            Math.Abs(offset.Dot(first.Normal)) <= PositionTolerance &&
            Math.Abs(offset.Dot(second.Normal)) <= PositionTolerance;
    }

    private static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private readonly record struct EndFitting(ModelPlaneOperation? Plane, bool Conflicts)
    {
        internal ModelPlaneOperation? Resolved => Conflicts ? null : Plane;

        internal EndFitting Add(ModelPlaneOperation plane)
        {
            if (Plane is null) return new(plane, false);

            // Table records can be stored out of creation order after a save.
            if (plane.RelationCreationTimeId > Plane.RelationCreationTimeId) return new(plane, false);
            if (plane.RelationCreationTimeId < Plane.RelationCreationTimeId) return this;
            return this with { Conflicts = Conflicts || !Coincides(Plane, plane) };
        }
    }
}
