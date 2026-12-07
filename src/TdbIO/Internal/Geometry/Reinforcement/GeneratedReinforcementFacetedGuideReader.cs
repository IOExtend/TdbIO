namespace TdbIO.Internal;

internal static partial class GeneratedReinforcementFacetedGuideReader
{
    private const double Tolerance = 1e-6;

    internal static ModelGeneratedReinforcementPaths? Read(ModelGeneratedReinforcementGroup group, ReinforcementCatalog? catalog)
    {
        if (catalog is null || group is not
            {
                StoredBounds: { } bounds,
                StoredPlaneOperationCount: 0,
                Members.Count: > 0 and var count,
                Source:
                {
                    HasAttachedLegSurfaceOrModifier: false, Splices.Count: 0, StoredPlaneOperationCount: 0,
                    StoredSubtype9Definition:
                    {
                        StoredFrame: { } frame,
                        Attributes: { Text12: { } grade, Text16: { } size, Field24: > 0 and var radius },
                        Elements8: { Count: >= 3 } faces,
                        Elements12: [{ Points: [var first, { Code: 40, Parameters: var parameters } middle, var last],
                            StoredSettings:
                            {
                                Field20: 1, Field24: 1, RequestedBarCount: null,
                                Values: [> 0 and var lead, >= 0 and var trail, > 0 and var pitch]
                            } }],
                    },
                },
            } ||
            !catalog.TryGetActualDiameter(grade, size, out double diameter) || !Near(frame.AxisX.Dot(frame.AxisY), 0) ||
            !ReinforcementContourSectionReader.IsStraightVertex(first) || parameters != default ||
            !ReinforcementContourSectionReader.IsStraightVertex(last) ||
            !Near(first.Position.Y, middle.Position.Y) || !Near(first.Position.Y, last.Position.Y) ||
            !double.IsFinite(lead) || !double.IsFinite(trail) || !double.IsFinite(pitch) ||
            pitch <= Tolerance || lead < diameter / 2 || !double.IsFinite(radius + diameter / 2) ||
            ReadGuide(first.Position, middle.Position, last.Position) is not { } guide ||
            ReadFaces(faces) is not { } shell)
            return null;

        var (capY, tipY, direction, capOffset, sides) = shell;
        double bridgeY = capY + direction * (lead + capOffset);
        bool straight = count == 1 && Near(bounds.Min.Y, bridgeY) && Near(bounds.Max.Y, bridgeY) && capOffset == 0;
        if (!(direction * (tipY - bridgeY) > Tolerance)) return null;

        double limit = guide.Length - trail;
        double finalStation = straight ? lead : lead + pitch * count;
        if (!(finalStation <= limit + Tolerance) || !straight && limit - finalStation >= pitch - Tolerance)
            return null;

        var paths = new ModelReinforcementPath[count];
        var min = new ModelVector3D(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
        var max = new ModelVector3D(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
        for (int i = 0; i < count; i++)
        {
            double station = straight ? lead : lead + (i + 1) * pitch;
            if (ReadSection(sides, guide, station, lead, diameter, straight) is not { } section)
                return null;

            var (inner, outer) = section;
            var (a, b) = direction > 0 ? (outer, inner) : (inner, outer);
            ModelVector3D[] corners = straight
                ? [a with { Y = bridgeY }, b with { Y = bridgeY }]
                : [a with { Y = tipY }, a with { Y = bridgeY }, b with { Y = bridgeY }, b with { Y = tipY }];

            foreach (var p in corners)
            {
                min = new(Math.Min(min.X, p.X), Math.Min(min.Y, p.Y), Math.Min(min.Z, p.Z));
                max = new(Math.Max(max.X, p.X), Math.Max(max.Y, p.Y), Math.Max(max.Z, p.Z));
            }

            var points = corners.Select(frame.ToModelPoint).ToArray();
            if (points.Any(p => !Finite(p))) return null;
            var path = straight ? new ModelReinforcementPath(points, []) :
                ReinforcementBendPath.CreatePlainPolyline(points, radius + diameter / 2);
            if (path is null) return null;
            paths[i] = path;
        }

        return Near(min, bounds.Min) && Near(max, bounds.Max) ? new(grade, size, diameter, Array.AsReadOnly(paths)) : null;
    }

    internal static ArcGuide? ReadGuide(ModelVector3D a, ModelVector3D b, ModelVector3D c)
    {
        if (!Finite(a) || !Finite(b) || !Finite(c)) return null;
        double bx = b.X - a.X, bz = b.Z - a.Z;
        double cx = c.X - a.X, cz = c.Z - a.Z;
        double cross = bx * cz - bz * cx;
        if (!(Math.Abs(cross) > Tolerance) || !double.IsFinite(cross)) return null;

        double bb = bx * bx + bz * bz, cc = cx * cx + cz * cz;
        double x = (bb * cz - cc * bz) / (2 * cross);
        double z = (bx * cc - cx * bb) / (2 * cross);
        double radius = double.Hypot(x, z);
        if (!double.IsFinite(radius) || !(radius > Tolerance)) return null;

        var center = new ModelVector3D(a.X + x, a.Y, a.Z + z);
        var start = new ModelVector3D(-x / radius, 0, -z / radius);
        var tangent = new ModelVector3D(-start.Z, 0, start.X);
        if (cross < 0) tangent = Scale(tangent, -1);
        double middleAngle = Angle(b);
        double endAngle = Angle(c);
        double length = endAngle * radius;
        return middleAngle > 0 && endAngle > middleAngle && double.IsFinite(length)
            ? new(center, start, tangent, radius, length) : null;

        double Angle(ModelVector3D point)
        {
            var radial = Subtract(point, center);
            double angle = Math.Atan2(radial.Dot(tangent), radial.Dot(start));
            return angle < 0 ? angle + 2 * Math.PI : angle;
        }
    }

    private static Shell? ReadFaces(IReadOnlyList<ReinforcementSubtype9Element> faces)
    {
        var sides = new List<Side>(faces.Count - 1);
        (double Y, int Direction, double Offset)? cap = null;
        Span<ModelVector3D> vertices = stackalloc ModelVector3D[4];
        foreach (var face in faces)
        {
            if (face is not { Points: { Count: >= 4 } points, LegFacePlacement: { Reversed: false } placement })
                return null;
            var first = points[0].Position;
            if (points.All(p => Near(p.Position.Y, first.Y)))
            {
                if (cap.HasValue || placement.Layer != 1 || !double.IsFinite(placement.Offset) ||
                    CapDirection(points, first) is not int direction)
                    return null;
                cap = (first.Y, direction, placement.Offset);
                continue;
            }

            if (placement is not { Layer: 1 or 2, Offset: 0 } ||
                !ReinforcementContourSectionReader.TryReadQuadrilateral(points, vertices) ||
                !Near(vertices[0].Y, vertices[1].Y) || !Near(vertices[2].Y, vertices[3].Y) ||
                !Near(vertices[0].X, vertices[3].X) || !Near(vertices[0].Z, vertices[3].Z) ||
                !Near(vertices[1].X, vertices[2].X) || !Near(vertices[1].Z, vertices[2].Z) ||
                Subtract(vertices[1], vertices[0]).Cross(Subtract(vertices[3], vertices[0])).Unit() is not { } normal)
                return null;

            sides.Add(new(vertices[0], vertices[1], normal, vertices[3].Y, placement.Layer));
        }

        if (cap is not { } end || sides.Count < 2) return null;
        double tip = sides[0].TipY;
        if (!(end.Direction * (tip - end.Y) > Tolerance) || sides.Any(side => !Near(side.Start.Y, end.Y) || !Near(side.TipY, tip)))
            return null;

        return new(end.Y, tip, end.Direction, end.Offset, sides);
    }

    private static int? CapDirection(IReadOnlyList<GeometryListPoint> points, ModelVector3D origin)
    {
        double twiceArea = 0;
        for (int i = 0; i < points.Count; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            if (!ReinforcementContourSectionReader.IsStraightVertex(a) || !Finite(a.Position))
                return null;
            twiceArea += Subtract(a.Position, origin).Cross(Subtract(b.Position, origin)).Y;
        }
        return double.IsFinite(twiceArea) && Math.Abs(twiceArea) > Tolerance ? Math.Sign(twiceArea) : null;
    }

    private static (ModelVector3D Inner, ModelVector3D Outer)? ReadSection(IReadOnlyList<Side> sides, ArcGuide guide,
        double station, double inset, double diameter, bool straight)
    {
        double angle = station / guide.Radius;
        var ray = Add(Scale(guide.Start, Math.Cos(angle)), Scale(guide.Tangent, Math.Sin(angle)));

        Span<(double Raw, double Axis, int Layer, double Facing)> hits = stackalloc (double, double, int, double)[2];
        int count = 0;
        foreach (var side in sides)
        {
            double facing = ray.Dot(side.Normal);
            if (Math.Abs(facing) <= Tolerance) continue;
            double distance = Subtract(side.Start, guide.Center).Dot(side.Normal) / facing;
            if (!(distance > 0)) continue;

            var chord = Subtract(side.End, side.Start);
            var p = Add(guide.Center, Scale(ray, distance));
            double projection = Subtract(p, side.Start).Dot(chord) / chord.Dot(chord);
            if (!(projection >= -Tolerance && projection <= 1 + Tolerance)) continue;
            if (count == 2) return null;

            // The straight end bar follows the unshifted layer-2 sides.
            double offset = straight ? 0 : inset + (side.Layer - 1) * diameter;
            hits[count++] = (distance, distance + offset / facing, side.Layer, facing);
        }

        if (count != 2) return null;
        if (hits[0].Raw > hits[1].Raw) (hits[0], hits[1]) = (hits[1], hits[0]);
        var (inner, outer) = (hits[0], hits[1]);
        if (inner.Facing <= 0 || outer.Facing >= 0 || inner.Axis <= 0 || !(outer.Axis - inner.Axis > Tolerance) ||
            !double.IsFinite(outer.Axis) || straight && (inner.Layer != 2 || outer.Layer != 2))
            return null;

        return (Add(guide.Center, Scale(ray, inner.Axis)), Add(guide.Center, Scale(ray, outer.Axis)));
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= Tolerance;
    private static bool Near(ModelVector3D a, ModelVector3D b) => Near(a.X, b.X) && Near(a.Y, b.Y) && Near(a.Z, b.Z);
    private static bool Finite(ModelVector3D p) => double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z);
    private static ModelVector3D Add(ModelVector3D a, ModelVector3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    private static ModelVector3D Subtract(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    private static ModelVector3D Scale(ModelVector3D a, double factor) => new(a.X * factor, a.Y * factor, a.Z * factor);

    internal readonly record struct ArcGuide(ModelVector3D Center, ModelVector3D Start, ModelVector3D Tangent, double Radius, double Length);
    private readonly record struct Side(ModelVector3D Start, ModelVector3D End, ModelVector3D Normal, double TipY, int Layer);
    private readonly record struct Shell(double CapY, double TipY, int Direction, double Offset, IReadOnlyList<Side> Sides);
}
