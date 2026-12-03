namespace TdbIO.Internal;

internal static partial class RebarLegSurfaceGeometryReader
{
    private const double PlaneTolerance = 1e-5;
    private const double DirectionTolerance = 1e-8;

    internal static ModelRebarLegSurfaceContour? ReadPlanar(ModelPart part, RebarLegSurfacePick pick,
        ProfileCatalogDocument? profileCatalog)
    {
        if (part.ResolveRectangularMemberGeometry() is not { } stock)
            return null;
        var fitted = part.ResolveFittedRectangularMemberGeometry();
        var start = fitted?.StartContour ?? Corners(stock, stock.StartCenter);
        var end = fitted?.EndContour ?? Corners(stock, stock.EndCenter);
        foreach (var operation in part.PlaneOperations)
        {
            if (!operation.IsFitting || !(OnPlane(start, operation.Origin, operation.Normal) ||
                OnPlane(end, operation.Origin, operation.Normal)))
                return null;
        }

        return FindFace(start, end, pick) is { } face && ReadCuts(part, profileCatalog) is { } cuts
            ? ReadFace(face, cuts, pick.Point) : null;
    }

    private static IReadOnlyList<FaceCut>? ReadCuts(ModelPart part, ProfileCatalogDocument? profileCatalog)
    {
        var cuts = new List<FaceCut>(part.GeometryOperations.Count);
        foreach (var operation in part.GeometryOperations)
        {
            var operand = operation.Operand;
            if (!operation.IsCut || operand.GeometryOperations.Count != 0 ||
                operand.PlaneOperations.Any(plane => plane.Relation.Type != 12))
                return null;
            var trims = operand.PlaneOperations.Select(plane => new ModelCutBoundaryPlane(plane.Origin, plane.Normal)).ToArray();
            var plate = operation.ResolveContourCutGeometry(profileCatalog);
            var prism = operation.ResolveFiniteCutPrismGeometry() ?? plate?.ResolveConvexPrismGeometry();
            if (prism is null && plate is null)
                return null;
            cuts.Add(new(prism, plate, trims));
        }
        return cuts;
    }

    private static ModelRebarLegSurfaceContour? ReadFace(IReadOnlyList<ModelVector3D> face,
        IReadOnlyList<FaceCut> cuts, ModelVector3D? pickedPoint)
    {
        if (Delta(face[1], face[0]).Unit() is not { } x ||
            Delta(face[1], face[0]).Cross(Delta(face[^1], face[0])).Unit() is not { } normal)
            return null;
        var plane = new FacePlane(face[0], x, normal.Cross(x), normal);
        var boundary = face.Select(plane.Project).ToArray();
        if (!ValidRing(boundary))
            return null;

        var tools = new List<FacePoint[]>();
        foreach (var cut in cuts)
        {
            if (cut.Prism is { } prism)
            {
                var planes = prism.SidePlanes.Append(prism.StartPlane).Append(prism.EndPlane).Concat(cut.Trims);
                var contour = ClipToPlanes(boundary, plane, planes);
                if (contour.Length >= 3 && ConvexFaceDifference.TwiceArea(contour) > 0)
                    tools.Add(contour);
            }
            else if (cut.Plate is not { } plate || !AddPlateSections(tools, plane, plate, cut.Trims))
                return null;
        }

        FacePoint? point = pickedPoint is { } pick ? plane.Project(pick) : null;
        if (tools.Count == 0)
            return point is not { } p || ConvexFaceDifference.Contains(boundary, p)
                ? new(normal, Array.AsReadOnly(face.ToArray()), []) : null;
        if (ConvexFaceDifference.Read(boundary, tools) is not { } loops)
            return null;
        FacePoint[]? outer = null;
        var holes = new List<IReadOnlyList<FacePoint>>();
        foreach (var loop in loops.Where(loop => ConvexFaceDifference.TwiceArea(loop) > 0))
        {
            if (point is { } p && !ConvexFaceDifference.Contains(loop, p))
                continue;
            if (outer is not null)
                return null;
            outer = loop;
        }
        if (outer is null)
            return null;
        foreach (var loop in loops.Where(loop => ConvexFaceDifference.TwiceArea(loop) < 0))
        {
            if (!ConvexFaceDifference.Contains(outer, loop[0]))
                continue;
            if (point is { } p && ConvexFaceDifference.Contains(loop, p))
                return null;
            holes.Add(loop);
        }
        return new(normal, Array.AsReadOnly(outer.Select(plane.Lift).ToArray()), holes
            .Select(loop => (IReadOnlyList<ModelVector3D>)Array.AsReadOnly(loop.Select(plane.Lift).ToArray()))
            .ToList().AsReadOnly());
    }

    private static IReadOnlyList<ModelVector3D>? FindFace(IReadOnlyList<ModelVector3D> start,
        IReadOnlyList<ModelVector3D> end, RebarLegSurfacePick pick)
    {
        IReadOnlyList<ModelVector3D>[] faces = new IReadOnlyList<ModelVector3D>[6];
        faces[0] = start.Reverse().ToArray();
        faces[1] = end;
        for (int i = 0; i < 4; i++)
        {
            int next = (i + 1) % 4;
            faces[i + 2] = [start[i], start[next], end[next], end[i]];
        }
        IReadOnlyList<ModelVector3D>? match = null;
        foreach (var face in faces)
        {
            if (!OnPlane(face, pick.Point, pick.Normal) ||
                Delta(face[1], face[0]).Cross(Delta(face[^1], face[0])).Unit() is not { } normal ||
                normal.Dot(pick.Normal) < 1 - DirectionTolerance)
                continue;
            if (match is not null)
                return null;
            match = face;
        }
        return match;
    }

    private static bool OnPlane(IReadOnlyList<ModelVector3D> points, ModelVector3D origin, ModelVector3D normal) =>
        points.All(point => Math.Abs(Delta(point, origin).Dot(normal)) <= PlaneTolerance);

    private static ModelVector3D[] Corners(ModelRectangularMemberGeometry member, ModelVector3D center)
    {
        double w = member.Section.Width / 2, h = member.Section.Height / 2;
        return [Corner(-w, -h), Corner(w, -h), Corner(w, h), Corner(-w, h)];

        ModelVector3D Corner(double u, double v) =>
            Along(Along(center, member.WidthAxis, u), member.HeightAxis, v);
    }

    private static FacePoint[] ClipToPlanes(FacePoint[] boundary, FacePlane target, IEnumerable<ModelCutBoundaryPlane> planes)
    {
        var result = boundary;
        foreach (var plane in planes)
        {
            if (result.Length < 3) return [];
            double u = target.X.Dot(plane.Normal), v = target.Y.Dot(plane.Normal);
            double distance = Delta(target.Origin, plane.Origin).Dot(plane.Normal);
            // A tool touching the face from outside does not remove material behind it.
            if (Math.Abs(distance) <= ConvexFaceDifference.Tolerance &&
                Math.Abs(u) <= DirectionTolerance && Math.Abs(v) <= DirectionTolerance &&
                plane.Normal.Dot(target.Normal) < 0)
                return [];
            var next = new List<FacePoint>();
            var a = result[^1];
            double first = Distance(a);
            foreach (var b in result)
            {
                double last = Distance(b);
                if ((first > 0) != (last > 0))
                {
                    double t = first / (first - last);
                    AddDistinct(next, new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t));
                }
                if (last <= 0)
                    AddDistinct(next, b);
                a = b;
                first = last;
            }
            if (next.Count > 1 && Near(next[0], next[^1]))
                next.RemoveAt(next.Count - 1);
            result = next.ToArray();

            double Distance(FacePoint point)
            {
                double value = distance + point.X * u + point.Y * v;
                return Math.Abs(value) <= ConvexFaceDifference.Tolerance ? 0 : value;
            }
        }
        return result;
    }

    private static bool AddPlateSections(List<FacePoint[]> tools, FacePlane target, ModelPlateGeometry plate,
        IEnumerable<ModelCutBoundaryPlane> trims)
    {
        double tilt = target.Normal.Dot(plate.Normal);
        if (Math.Abs(tilt) > DirectionTolerance || Math.Abs(tilt) * plate.Thickness > PlaneTolerance ||
            plate.Normal.Cross(target.Normal).Unit() is not { } along)
            return OutsidePlate(target, plate);

        var vertices = plate.NegativeFace;
        var arcs = plate.Arcs.ToDictionary(arc => arc.StartVertexIndex);
        var crossings = new List<double>();
        for (int i = 0; i < vertices.Count; i++)
        {
            var start = vertices[i];
            var end = vertices[(i + 1) % vertices.Count];
            double first = target.Distance(start), last = target.Distance(end);
            if (Math.Abs(first) <= PlaneTolerance || Math.Abs(last) <= PlaneTolerance)
                return false;

            if (!arcs.TryGetValue(i, out var arc))
            {
                if ((first > 0) != (last > 0))
                {
                    var point = Along(start, Delta(end, start), first / (first - last));
                    crossings.Add(Delta(point, target.Origin).Dot(along));
                }
                continue;
            }
            var center = Along(arc.Center, plate.Normal, -plate.Thickness / 2);
            double centerDistance = target.Distance(center);
            double offset = Math.Sqrt((arc.Radius - centerDistance) * (arc.Radius + centerDistance));
            if (!(offset > PlaneTolerance)) continue;

            var radial = Delta(start, center);
            var projectedCenter = Along(center, target.Normal, -centerDistance);
            AddArcCrossing(Along(projectedCenter, along, offset));
            AddArcCrossing(Along(projectedCenter, along, -offset));

            void AddArcCrossing(ModelVector3D point)
            {
                var direction = Delta(point, center);
                double angle = Math.Atan2(plate.Normal.Dot(radial.Cross(direction)), radial.Dot(direction));
                if (arc.SweepRadians < 0) angle = -angle;
                if (angle < 0) angle += 2 * Math.PI;
                if (angle < Math.Abs(arc.SweepRadians))
                    crossings.Add(Delta(point, target.Origin).Dot(along));
            }
        }
        if (crossings.Count % 2 != 0)
            return false;
        crossings.Sort();
        double depth = Delta(vertices[0], target.Origin).Dot(plate.Normal);
        var side = Along(target.Origin, plate.Normal, depth);
        for (int i = 0; i < crossings.Count; i += 2)
        {
            if (crossings[i + 1] - crossings[i] <= PlaneTolerance)
                continue;
            var a = Along(side, along, crossings[i]);
            var b = Along(side, along, crossings[i + 1]);
            FacePoint[] ring = [target.Project(a), target.Project(b),
                target.Project(Along(b, plate.Normal, plate.Thickness)),
                target.Project(Along(a, plate.Normal, plate.Thickness))];
            if (!ValidRing(ring)) return false;
            if (ConvexFaceDifference.TwiceArea(ring) < 0)
                Array.Reverse(ring);
            var section = ClipToPlanes(ring, target, trims);
            if (section.Length >= 3 && ConvexFaceDifference.TwiceArea(section) > 0)
                tools.Add(section);
        }
        return true;
    }

    private static bool OutsidePlate(FacePlane target, ModelPlateGeometry plate)
    {
        double low = double.PositiveInfinity, high = double.NegativeInfinity;
        foreach (var point in plate.NegativeFace.Concat(plate.PositiveFace))
        {
            double distance = target.Distance(point);
            low = Math.Min(low, distance);
            high = Math.Max(high, distance);
        }
        // Each circular segment is contained by its complete circle on each plate face.
        var radial = target.Normal.Cross(plate.Normal);
        double halfDepth = Math.Abs(target.Normal.Dot(plate.Normal)) * plate.Thickness / 2;
        foreach (var arc in plate.Arcs)
        {
            double halfSpan = arc.Radius * double.Hypot(double.Hypot(radial.X, radial.Y), radial.Z) + halfDepth;
            double center = target.Distance(arc.Center);
            low = Math.Min(low, center - halfSpan);
            high = Math.Max(high, center + halfSpan);
        }
        return low > PlaneTolerance || high < -PlaneTolerance;
    }

    private static bool ValidRing(FacePoint[] ring) =>
        ring.All(point => Math.Abs(point.X) <= 1e7 && Math.Abs(point.Y) <= 1e7) &&
        Math.Abs(ConvexFaceDifference.TwiceArea(ring)) > PlaneTolerance * PlaneTolerance;

    private static void AddDistinct(List<FacePoint> points, FacePoint point)
    {
        if (points.Count == 0 || !Near(points[^1], point))
            points.Add(point);
    }

    private static bool Near(FacePoint first, FacePoint last) =>
        double.Hypot(first.X - last.X, first.Y - last.Y) <= ConvexFaceDifference.Tolerance;

    private static ModelVector3D Delta(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static ModelVector3D Along(ModelVector3D a, ModelVector3D v, double t) =>
        new(a.X + v.X * t, a.Y + v.Y * t, a.Z + v.Z * t);

    private sealed record FaceCut(ModelCutPrismGeometry? Prism, ModelPlateGeometry? Plate,
        IReadOnlyList<ModelCutBoundaryPlane> Trims);

    private readonly record struct FacePlane(ModelVector3D Origin, ModelVector3D X, ModelVector3D Y, ModelVector3D Normal)
    {
        internal FacePoint Project(ModelVector3D point)
        {
            var delta = Delta(point, Origin);
            return new(delta.Dot(X), delta.Dot(Y));
        }

        internal ModelVector3D Lift(FacePoint point) => Along(Along(Origin, X, point.X), Y, point.Y);

        internal double Distance(ModelVector3D point) => Delta(point, Origin).Dot(Normal);
    }
}
