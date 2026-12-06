using System.Globalization;

namespace TdbIO.Internal;

internal static class CenteredPlateReader
{
    internal static (ModelPlateGeometry? ExplicitPlate, ModelPlateGeometry? NumericPlate) ReadPart(
        ObjectRow obj, PartAttrRow attributes, string profile, string parameters, ModelPartFrame? frame,
        ModelPartGeometry? geometry, PositioningRow? positioning, ModelPoint? start, ModelPoint? end)
    {
        if (obj.Subtype != 1 || obj.Type is not (2 or 11 or 39) || frame is not { } basis ||
            geometry is not { Root.KindCode: 1, Points: { Count: >= 3 } points } ||
            positioning is not { } row)
            return default;

        if (obj.Type == 39)
        {
            if (attributes is not { ObjType: 39, FormType: 2, Profile: "PL" } ||
                points.Count != 3 || points.Any(p => p.Code != 0) ||
                !ParametricSectionReader.HasUnshiftedSectionPosition(row) ||
                !TryReadThickness(parameters.AsSpan(), out double bevelDepth))
                return default;
            return (Read(bevelDepth, basis, points), null);
        }

        if (obj.Type == 11 && attributes is { ObjType: 11, FormType: 2 or 62 } &&
            string.Equals(attributes.Profile, "BL", StringComparison.OrdinalIgnoreCase))
            return (ReadPolygonalCut(parameters.AsSpan(), basis, points, row, start), null);

        if (obj.Type == 2 && attributes is { ObjType: 2, FormType: 2, Profile: "PL" } &&
            TryReadThickness(parameters.AsSpan(), out double positionedThickness))
            return (ReadExplicitPlate(positionedThickness, basis, points, row, start, end), null);

        if (!HasSupportedPositioning(row))
        {
            if (obj.Type == 11 && attributes is { ObjType: 11, FormType: 2, Profile: "" } &&
                TryReadThickness(parameters.AsSpan(), out double toolThickness))
                return (null, ReadEdgeReferencedPlate(toolThickness, basis, points, row, start, end));

            return default;
        }

        bool numericForm = attributes.FormType == 82 ||
            (obj.Type == 11 && attributes.FormType == 2 && row.IsDefault);
        if (numericForm && attributes is { Profile: "" } && attributes.ObjType == obj.Type &&
            TryReadThickness(parameters.AsSpan(), out double numericThickness))
        {
            var numericPlate = obj.Type == 2
                ? ReadNumericSlab(numericThickness, basis, points, row, start)
                : Read(numericThickness, basis, points);
            return (null, numericPlate);
        }

        if (obj.Type == 11 && (attributes is not { ObjType: 11, FormType: 2 } ||
            !string.Equals(attributes.Profile, "PL", StringComparison.OrdinalIgnoreCase) ||
            !row.IsDefault))
            return default;

        if (TryReadPlateProfile(profile, out double thickness))
            return (Read(thickness, basis, points), null);

        return default;
    }

    private static bool TryReadPlateProfile(string profile, out double thickness)
    {
        thickness = 0;
        return profile.StartsWith("PL", StringComparison.OrdinalIgnoreCase) &&
            TryReadThickness(profile.AsSpan(2), out thickness);
    }

    private static bool TryReadThickness(ReadOnlySpan<char> value, out double thickness) =>
        double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out thickness) &&
        double.IsFinite(thickness) && thickness > 0;

    private static bool HasSupportedPositioning(PositioningRow positioning, bool allowCenteredOffset = false)
    {
        if (!positioning.HasZeroNonDepthFields(planeCode: 0))
            return false;

        float depthOffset = positioning.DepthOffset;
        // In these variants the saved contour is already on the positioned midplane.
        return positioning.DepthCode switch
        {
            0 => allowCenteredOffset ? float.IsFinite(depthOffset) : depthOffset == 0,
            1 => depthOffset == 0,
            2 => float.IsFinite(depthOffset),
            _ => false,
        };
    }

    private static ModelPlateGeometry? ReadExplicitPlate(double thickness, ModelPartFrame frame,
        IReadOnlyList<GeometryListPoint> contour, PositioningRow positioning, ModelPoint? start, ModelPoint? end)
    {
        if (HasSupportedPositioning(positioning))
            return Read(thickness, frame, contour) ??
                ReadAnchoredPlanarPlate(thickness, frame, contour, positioning, start, end) ??
                ReadOverrunningChamfer(thickness, frame, contour, positioning, start);

        return ReadShiftedDepthPlate(thickness, frame, contour, positioning, start) ??
            ReadEdgeReferencedPlate(thickness, frame, contour, positioning, start, end);
    }

    private static ModelPlateGeometry? ReadOverrunningChamfer(double thickness, ModelPartFrame frame,
        IReadOnlyList<GeometryListPoint> contour, PositioningRow positioning, ModelPoint? start)
    {
        if (positioning.DepthCode != 2 || start is not { } anchor || contour.Count != 4 ||
            !IsOrthonormal(frame.Axes.FirstDirection, frame.Axes.SecondDirection) ||
            contour.Any(point => !IsFinite(point.Position) || Math.Abs(point.Position.Z) > 1e-8))
            return null;

        int cornerIndex = -1;
        float trim = 0;
        for (int i = 0; i < contour.Count; i++)
        {
            var point = contour[i];
            if (point is { Code: 0, Parameters: (0, 0, 0, 0) }) continue;
            var parameters = point.Parameters;
            if (cornerIndex >= 0 || point.Code != 10 || parameters.Field256 != parameters.Field296 ||
                !float.IsFinite(parameters.Field256) || parameters.Field256 <= 0 ||
                parameters.Field376 != 0 || parameters.Field416 != 0)
                return null;
            cornerIndex = i;
            trim = parameters.Field256;
        }
        if (cornerIndex < 0) return null;

        var a = contour[cornerIndex].Position;
        var b = contour[(cornerIndex + 1) % 4].Position;
        var c = contour[(cornerIndex + 2) % 4].Position;
        var d = contour[(cornerIndex + 3) % 4].Position;
        double side = Turn(a, b, c);
        if (!(side * Turn(b, c, d) > 0 && side * Turn(c, d, a) > 0 && side * Turn(d, a, b) > 0))
            return null;

        double before = EdgeLength(a, d), after = EdgeLength(a, b);
        if (!((before < trim && trim < after) || (after < trim && trim < before)))
            return null;

        // Tekla keeps both chamfer points on their original rays, even beyond an adjacent vertex.
        var first = TrimPoint(a, d, trim / before);
        var second = TrimPoint(a, b, trim / after);
        int otherEdge = before < trim ? 3 : 2;
        var from = otherEdge == 3 ? c : b;
        var to = otherEdge == 3 ? d : c;
        double atFrom = Turn(first, second, from), atTo = Turn(first, second, to);
        double atFirst = Turn(from, to, first), atSecond = Turn(from, to, second);
        double fraction = atFirst / (atFirst - atSecond);
        if (!(atFrom * atTo < 0 && atFirst * atSecond < 0 && fraction > 0 && fraction < 1))
            return null;

        var plate = ReadFaces(thickness, frame, [first, second, b with { Z = 0 }, c with { Z = 0 }, d with { Z = 0 }],
            arcs: null, crossing: new(otherEdge, fraction));
        return plate is not null && MatchesAnchor(frame.Origin, plate.Normal, anchor, -positioning.DepthOffset - thickness / 2)
            ? plate : null;

        static double Turn(ModelVector3D origin, ModelVector3D p, ModelVector3D q) =>
            (p.X - origin.X) * (q.Y - origin.Y) - (p.Y - origin.Y) * (q.X - origin.X);
    }

    private static ModelPlateGeometry? ReadShiftedDepthPlate(double thickness, ModelPartFrame frame,
        IReadOnlyList<GeometryListPoint> contour, PositioningRow positioning, ModelPoint? start)
    {
        float depthOffset = positioning.DepthOffset;
        if (positioning.DepthCode is not (0 or 1) || !positioning.HasZeroNonDepthFields(planeCode: 0) ||
            !float.IsFinite(depthOffset) || start is not { } anchor ||
            contour.Any(point => point.Code != 0 && (positioning.DepthCode != 1 || point.Code != 10)) ||
            Read(thickness, frame, contour) is not { } plate)
            return null;

        // K10 already places the midplane relative to K13.
        double offset = positioning.DepthCode == 1 ? thickness / 2 + depthOffset : depthOffset;
        return MatchesAnchor(frame.Origin, plate.Normal, anchor, offset) ? plate : null;
    }

    private static ModelPlateGeometry? ReadAnchoredPlanarPlate(double thickness, ModelPartFrame frame,
        IReadOnlyList<GeometryListPoint> contour, PositioningRow positioning, ModelPoint? start, ModelPoint? end)
    {
        const double planeToleranceMm = 0.0001;
        if (!positioning.IsDefault || start is not { } first || end is not { } last ||
            contour.Any(point => point.Code != 0 || point.Parameters != default) ||
            !IsOrthonormal(frame.Axes.FirstDirection, frame.Axes.SecondDirection) ||
            Read(thickness, frame, contour, planeToleranceMm) is not { } plate)
            return null;

        // Both K13 endpoints confirm the projected first edge on the stored midplane.
        double half = thickness / 2;
        return MatchesAnchor(plate.PositiveFace[0], plate.Normal, first, half) &&
            MatchesAnchor(plate.PositiveFace[1], plate.Normal, last, half) ? plate : null;
    }

    private static ModelPlateGeometry? ReadEdgeReferencedPlate(double thickness, ModelPartFrame frame,
        IReadOnlyList<GeometryListPoint> contour, PositioningRow positioning, ModelPoint? start, ModelPoint? end)
    {
        if (positioning.DepthCode != 2 || !positioning.HasZeroNonDepthFields(planeCode: 1) ||
            positioning.DepthOffset != 0 || start is not { } startAnchor || end is not { } endAnchor ||
            contour.Count != 4 || contour.Any(point => point.Code != 0 || point.Parameters != default) ||
            Read(thickness, frame, contour) is not { PositiveFace.Count: 4 } plate)
            return null;

        // Both K13 points must anchor the first edge on the positive face of the contour placed at K10.
        return MatchesAnchor(plate.PositiveFace[0], plate.Normal, startAnchor, 0) &&
            MatchesAnchor(plate.PositiveFace[1], plate.Normal, endAnchor, 0) ? plate : null;
    }

    private static ModelPlateGeometry? ReadPolygonalCut(ReadOnlySpan<char> parameters, ModelPartFrame frame,
        IReadOnlyList<GeometryListPoint> contour, PositioningRow positioning, ModelPoint? start)
    {
        if (positioning.DepthCode != 0 || !HasSupportedPositioning(positioning, allowCenteredOffset: true) ||
            start is not { } anchor || !TryReadThickness(parameters, out double thickness) ||
            Read(thickness, frame, contour) is not { } cutter)
            return null;

        // K10 stores the positioned contour origin. K13 retains its reference point before the depth offset.
        double offset = positioning.DepthOffset;
        return MatchesAnchor(frame.Origin, cutter.Normal, anchor, offset) ? cutter : null;
    }

    private static bool MatchesAnchor(ModelVector3D origin, ModelVector3D normal, ModelPoint anchor, double offset)
    {
        const double anchorTolerance = 0.001;
        double x = origin.X - anchor.X - normal.X * offset;
        double y = origin.Y - anchor.Y - normal.Y * offset;
        double z = origin.Z - anchor.Z - normal.Z * offset;
        return double.Hypot(double.Hypot(x, y), z) <= anchorTolerance;
    }

    private static ModelPlateGeometry? ReadNumericSlab(double thickness, ModelPartFrame frame,
        IReadOnlyList<GeometryListPoint> contour, PositioningRow positioning, ModelPoint? start)
    {
        var plate = Read(thickness, frame, contour);
        if (plate is not null || start is not { } anchor || !positioning.HasZeroNonDepthFields(planeCode: 0) ||
            positioning.DepthCode != 2 || positioning.DepthOffset != 0 ||
            contour.Any(point => point.Code != 0 || point.Parameters != default))
            return plate;

        // The signed offset puts K13 on the positive face even when the contour has local Z roundoff.
        const double slabPlaneToleranceMm = 1e-7;
        return Read(thickness, frame, contour, slabPlaneToleranceMm) is { } projected &&
            MatchesAnchor(frame.Origin, projected.Normal, anchor, -thickness / 2) ? projected : null;
    }

    private static ModelPlateGeometry? Read(double thickness, ModelPartFrame frame,
        IReadOnlyList<GeometryListPoint> contour) => Read(thickness, frame, contour, planeToleranceMm: 1e-8);

    private static ModelPlateGeometry? Read(double thickness, ModelPartFrame frame,
        IReadOnlyList<GeometryListPoint> contour, double planeToleranceMm)
    {
        if (ReadPlanarBoundary(contour, planeToleranceMm, out var arcs) is not { } boundary)
            return null;
        return ReadFaces(thickness, frame, boundary, arcs);
    }

    private static ModelPlateGeometry? ReadFaces(double thickness, ModelPartFrame frame,
        IReadOnlyList<ModelVector3D> boundary, List<ModelPlateArc>? arcs, ModelPlateChamferCrossing? crossing = null)
    {
        int count = boundary.Count;

        ModelVector3D a = frame.Axes.FirstDirection;
        ModelVector3D b = frame.Axes.SecondDirection;
        var cross = new ModelVector3D(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        double length = double.Hypot(double.Hypot(cross.X, cross.Y), cross.Z);
        if (!double.IsFinite(length) || length == 0)
            return null;

        if (arcs is not null && !IsOrthonormal(a, b))
            return null;

        var normal = new ModelVector3D(cross.X / length, cross.Y / length, cross.Z / length);
        double half = thickness / 2;
        if (half == 0)
            return null;

        var negativeFace = new ModelVector3D[count];
        var positiveFace = new ModelVector3D[count];
        var first = boundary[0];
        double twiceArea = 0;
        for (int i = 0; i < count; i++)
        {
            ModelVector3D point = boundary[i];
            ModelVector3D next = boundary[(i + 1) % count];
            if (point == next) return null;

            twiceArea += (point.X - first.X) * (next.Y - first.Y) - (point.Y - first.Y) * (next.X - first.X);
            ModelVector3D center = ToModelPoint(point);
            negativeFace[i] = Offset(center, normal, -half);
            positiveFace[i] = Offset(center, normal, half);
            if (!IsFinite(negativeFace[i]) || !IsFinite(positiveFace[i]) || negativeFace[i] == positiveFace[i])
                return null;
        }

        if (arcs is not null)
        {
            for (int i = 0; i < arcs.Count; i++)
            {
                ModelVector3D center = ToModelPoint(arcs[i].Center);
                if (!IsFinite(center)) return null;
                ModelPlateArc arc = arcs[i];
                twiceArea += arc.Radius * arc.Radius * (arc.SweepRadians - Math.Sin(arc.SweepRadians));
                arcs[i] = arc with { Center = center };
            }
        }
        return double.IsFinite(twiceArea) && twiceArea != 0
            ? new ModelPlateGeometry(thickness, normal, negativeFace, positiveFace, arcs?.ToArray())
                { ChamferCrossing = crossing }
            : null;

        ModelVector3D ToModelPoint(ModelVector3D point) => new(
            frame.Origin.X + point.X * a.X + point.Y * b.X,
            frame.Origin.Y + point.X * a.Y + point.Y * b.Y,
            frame.Origin.Z + point.X * a.Z + point.Y * b.Z);
    }

    private static List<ModelVector3D>? ReadPlanarBoundary(IReadOnlyList<GeometryListPoint> points,
        double planeToleranceMm, out List<ModelPlateArc>? arcs)
    {
        arcs = null;
        int count = points.Count;
        var first = points[0];
        var last = points[^1];
        // Treat roundoff in the stored normal coordinates as zero for the reconstructed contour.
        if (first.Position.X == last.Position.X && first.Position.Y == last.Position.Y)
        {
            if (first.Code != last.Code || first.Parameters != last.Parameters) return null;
            count--;
        }
        if (count < 3 || points.Any(point => Math.Abs(point.Position.Z) > planeToleranceMm))
            return null;

        var trims = new CornerTrim[count];
        for (int i = 0; i < count; i++)
        {
            var point = points[i];
            var parameters = point.Parameters;
            if (point.Code == 0 && parameters == default) continue;
            if (parameters.Field376 != 0 || parameters.Field416 != 0 || parameters.Field256 <= 0)
                return null;
            if (point.Code == 10 && parameters.Field256 == parameters.Field296)
            {
                trims[i] = new(parameters.Field256, default, 0);
                continue;
            }
            if (point.Code is not (20 or 30) || parameters.Field296 != 0 ||
                !TryReadArc(point, points[i == 0 ? count - 1 : i - 1].Position,
                    points[(i + 1) % count].Position, out trims[i]))
                return null;
        }

        if (ResolveSharedTangencies(points, trims) is not { } shared)
            return null;
        var boundary = new List<ModelVector3D>(count);
        if (shared[^1] is { } closing)
            boundary.Add(closing);
        for (int i = 0; i < count; i++)
        {
            ModelVector3D point = points[i].Position;
            CornerTrim trim = trims[i];
            if (trim.Distance == 0)
            {
                boundary.Add(point with { Z = 0 });
                continue;
            }
            int previousIndex = (i + count - 1) % count;
            if (!shared[previousIndex].HasValue)
            {
                ModelVector3D previous = points[previousIndex].Position;
                boundary.Add(TrimPoint(point, previous, trim.Distance / EdgeLength(point, previous)));
            }
            if (trim.Sweep != 0)
                (arcs ??= []).Add(new(boundary.Count - 1, trim.Center, trim.Radius, trim.Sweep));
            if (i == count - 1 && shared[i].HasValue)
                continue;
            ModelVector3D next = points[(i + 1) % count].Position;
            boundary.Add(shared[i] ?? TrimPoint(point, next, trim.Distance / EdgeLength(point, next)));
        }
        return boundary;
    }

    private static ModelVector3D?[]? ResolveSharedTangencies(IReadOnlyList<GeometryListPoint> points, CornerTrim[] trims)
    {
        int count = trims.Length;
        var shared = new ModelVector3D?[count];
        for (int i = 0; i < count; i++)
        {
            int next = (i + 1) % count;
            ModelVector3D a = points[i].Position, b = points[next].Position;
            double length = EdgeLength(a, b);
            if (!(length > 0) || !double.IsFinite(length)) return null;

            CornerTrim first = trims[i], second = trims[next];
            double used = first.Distance + second.Distance;
            if (length > used) continue;
            if (points[i].Code != 20 || points[next].Code != 20 ||
                shared[(i + count - 1) % count].HasValue || shared[next].HasValue)
                return null;

            // Radius is stored as a single. The apparent overlap can be smaller than its rounding uncertainty.
            double firstUncertainty = RadiusUncertainty(first), secondUncertainty = RadiusUncertainty(second);
            double scale = length / used;
            if (!double.IsFinite(firstUncertainty + secondUncertainty) ||
                (1 - scale) * first.Distance > firstUncertainty ||
                (1 - scale) * second.Distance > secondUncertainty)
                return null;

            trims[i] = Scale(first, a, scale);
            trims[next] = Scale(second, b, scale);
            shared[i] = TrimPoint(a, b, first.Distance / used);
        }
        return shared;

        static double RadiusUncertainty(CornerTrim trim) =>
            ((double)(float)trim.Radius - MathF.BitDecrement((float)trim.Radius)) / 2 * (trim.Distance / trim.Radius);

        static CornerTrim Scale(CornerTrim trim, ModelVector3D corner, double scale) => trim with
        {
            Distance = trim.Distance * scale,
            Radius = trim.Radius * scale,
            Center = TrimPoint(corner, trim.Center, scale),
        };
    }

    private static bool TryReadArc(GeometryListPoint corner, ModelVector3D previous, ModelVector3D next,
        out CornerTrim trim)
    {
        trim = default;
        var point = corner.Position;
        double before = EdgeLength(point, previous), after = EdgeLength(point, next);
        if (!(before > 0 && after > 0) || !double.IsFinite(before) || !double.IsFinite(after))
            return false;

        double ax = (previous.X - point.X) / before, ay = (previous.Y - point.Y) / before;
        double bx = (next.X - point.X) / after, by = (next.Y - point.Y) / after;
        double cross = ax * by - ay * bx;
        double dot = ax * bx + ay * by;
        if (cross == 0) return false;

        double radius = corner.Parameters.Field256;
        if (corner.Code == 30)
        {
            trim = new(radius, point with { Z = 0 }, Math.Atan2(cross, dot), radius);
            return true;
        }

        // A tangent round uses the interior angle bisector. Half-angle norms avoid cancellation near 0 or pi.
        double sum = double.Hypot(ax + bx, ay + by), difference = double.Hypot(ax - bx, ay - by);
        double distance = radius * sum / difference;
        double centerScale = 2 * radius / (sum * difference);
        var center = new ModelVector3D(point.X + (ax + bx) * centerScale, point.Y + (ay + by) * centerScale, 0);
        if (!IsFinite(center) || !double.IsFinite(distance) || distance <= 0)
            return false;
        trim = new(distance, center, Math.Atan2(-cross, -dot), radius);
        return true;
    }

    private static bool IsOrthonormal(ModelVector3D a, ModelVector3D b)
    {
        const double tolerance = 1e-8;
        return Math.Abs(Dot(a, a) - 1) <= tolerance && Math.Abs(Dot(b, b) - 1) <= tolerance &&
            Math.Abs(Dot(a, b)) <= tolerance;
    }

    private static double Dot(ModelVector3D a, ModelVector3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private readonly record struct CornerTrim(double Distance, ModelVector3D Center, double Sweep, double Radius = 0);

    private static double EdgeLength(ModelVector3D a, ModelVector3D b) =>
        double.Hypot(b.X - a.X, b.Y - a.Y);

    private static ModelVector3D TrimPoint(ModelVector3D from, ModelVector3D to, double ratio) =>
        new(from.X + (to.X - from.X) * ratio, from.Y + (to.Y - from.Y) * ratio, 0);

    private static ModelVector3D Offset(ModelVector3D point, ModelVector3D direction, double distance) =>
        new(point.X + direction.X * distance, point.Y + direction.Y * distance, point.Z + direction.Z * distance);

    private static bool IsFinite(ModelVector3D point) =>
        double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z);
}
