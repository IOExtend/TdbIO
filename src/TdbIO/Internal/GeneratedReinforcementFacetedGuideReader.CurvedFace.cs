namespace TdbIO.Internal;

internal static partial class GeneratedReinforcementFacetedGuideReader
{
    internal static ModelGeneratedReinforcementPaths? ReadCurvedFace(ModelGeneratedReinforcementGroup group,
        ReinforcementCatalog? catalog)
    {
        if (catalog is null || group is not
            {
                StoredBounds: { } bounds, StoredPlaneOperationCount: 0, Members.Count: >= 2 and var count,
                Source:
                {
                    HasAttachedLegSurfaceOrModifier: false, Splices.Count: 0, StoredPlaneOperationCount: 0,
                    StoredSubtype9Definition:
                    {
                        StoredFrame: { } frame,
                        Attributes: { Text12: { } grade, Text16: { } size },
                        Elements8: [{ Points: { Count: >= 4 } points, LegFacePlacement: { Layer: 2, Offset: 0, Reversed: false } }],
                        Elements12: [var primary, var control, var terminal],
                    },
                },
            } || !catalog.TryGetActualDiameter(grade, size, out double diameter) ||
            !Near(frame.AxisX.Dot(frame.AxisY), 0) || !Finite(bounds.Min) || !Finite(bounds.Max) ||
            !Near(bounds.Min.Y, bounds.Max.Y))
            return null;

        var firstVertex = points[0].Position;
        if (points.Any(p => !Near(p.Position.Y, firstVertex.Y)) || CapDirection(points, firstVertex) is not int direction ||
            ReadCrossGuide(primary, firstVertex.Y, count, primary: true) is not { } first ||
            ReadCrossGuide(control, firstVertex.Y, count, primary: false) is not { } middle ||
            ReadCrossGuide(terminal, firstVertex.Y, count, primary: false) is not { } last ||
            !IsBoundaryEdge(points, first) || !IsBoundaryEdge(points, last))
            return null;

        double elevation = bounds.Min.Y;
        // The saved layer-2 axis height includes base cover, the lower bar, and half the current bar.
        double cover = (elevation - firstVertex.Y) * direction - 1.5 * diameter;
        if (!(cover >= 0) || !double.IsFinite(cover) || frame.AxisZ.Cross(frame.AxisX).Unit() is not { } centerlineNormal)
            return null;

        var paths = new ModelReinforcementPath[count];
        double minX = double.PositiveInfinity, minZ = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxZ = double.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            double fraction = (double)i / (count - 1);
            var a = first.At(fraction);
            var b = middle.At(fraction);
            var c = last.At(fraction);
            if (ReadGuide(a, b, c) is not { } arc || !(arc.Length < Math.PI * arc.Radius) ||
                Trim(a, b, first.Axis, arc, cover, diameter / 2) is not { } start ||
                Trim(c, b, last.Axis, arc, cover, diameter / 2) is not { } end)
                return null;

            double from = Angle(arc, start), to = Angle(arc, end);
            double middleAngle = Angle(arc, b);
            if (!(from >= -Tolerance && from < middleAngle && middleAngle < to && to <= arc.Length / arc.Radius + Tolerance) ||
                !IsInside(points, arc, b, from, to))
                return null;

            minX = Math.Min(minX, Math.Min(start.X, end.X));
            maxX = Math.Max(maxX, Math.Max(start.X, end.X));
            minZ = Math.Min(minZ, Math.Min(start.Z, end.Z));
            maxZ = Math.Max(maxZ, Math.Max(start.Z, end.Z));

            var startPoint = frame.ToModelPoint(start with { Y = elevation });
            var endPoint = frame.ToModelPoint(end with { Y = elevation });
            var center = frame.ToModelPoint(arc.Center with { Y = elevation });
            var normal = arc.Start.Cross(arc.Tangent).Y > 0 ? centerlineNormal : Scale(centerlineNormal, -1);
            if (!Finite(startPoint) || !Finite(endPoint) || !Finite(center)) return null;
            paths[i] = new([startPoint, endPoint], [new(0, center, normal, arc.Radius, to - from)]);
        }

        return Near(minX, bounds.Min.X) && Near(maxX, bounds.Max.X) && Near(minZ, bounds.Min.Z) && Near(maxZ, bounds.Max.Z)
            ? new(grade, size, diameter, Array.AsReadOnly(paths)) : null;
    }

    private static CrossGuide? ReadCrossGuide(ReinforcementSubtype9Element element, double plane, int count, bool primary)
    {
        if (element is not { Points: [var a, var b], StoredSettings:
            {
                Field20: 1, Field24: 1,
                Values: [>= 0 and var lead, >= 0 and var trail], RequestedBarCount: var storedCount
            } } || storedCount != (primary ? count : (int?)null) ||
            !ReinforcementContourSectionReader.IsStraightVertex(a) || !ReinforcementContourSectionReader.IsStraightVertex(b) ||
            !Finite(a.Position) || !Finite(b.Position) || !Near(a.Position.Y, plane) || !Near(b.Position.Y, plane))
            return null;

        var start = a.Position with { Y = plane };
        var end = b.Position with { Y = plane };
        var span = Subtract(end, start);
        double length = double.Hypot(span.X, span.Z);
        if (!double.IsFinite(length) || !(length - lead - trail > Tolerance)) return null;
        return new(start, end, Scale(span, 1 / length), lead, length - lead - trail);
    }

    private static bool IsBoundaryEdge(IReadOnlyList<GeometryListPoint> points, CrossGuide guide)
    {
        for (int i = 0; i < points.Count; i++)
        {
            var a = points[i].Position;
            var b = points[(i + 1) % points.Count].Position;
            if (Near(a, guide.Start) && Near(b, guide.End) || Near(a, guide.End) && Near(b, guide.Start))
                return true;
        }
        return false;
    }

    private static ModelVector3D? Trim(ModelVector3D point, ModelVector3D inside, ModelVector3D edge,
        ArcGuide arc, double cover, double barRadius)
    {
        var inward = new ModelVector3D(-edge.Z, 0, edge.X);
        if (Subtract(inside, point).Dot(inward) < 0) inward = Scale(inward, -1);
        var radial = Subtract(point, arc.Center);
        double projection = radial.Dot(inward);
        double clearance = cover + barRadius * Math.Abs(projection / arc.Radius);
        double distance = projection + clearance;
        double alongSquared = (arc.Radius - distance) * (arc.Radius + distance);
        if (!(alongSquared > Tolerance) || !double.IsFinite(alongSquared)) return null;
        double along = Math.CopySign(Math.Sqrt(alongSquared), radial.Dot(edge));
        return Add(arc.Center, Add(Scale(inward, distance), Scale(edge, along)));
    }

    private static bool IsInside(IReadOnlyList<GeometryListPoint> boundary, ArcGuide arc, ModelVector3D middle,
        double from, double to)
    {
        bool inside = false;
        for (int i = 0; i < boundary.Count; i++)
        {
            var a = boundary[i].Position;
            var b = boundary[(i + 1) % boundary.Count].Position;
            if ((a.Z > middle.Z) != (b.Z > middle.Z) &&
                middle.X < a.X + (b.X - a.X) * ((middle.Z - a.Z) / (b.Z - a.Z)))
                inside = !inside;

            var edge = Subtract(b, a);
            double length = double.Hypot(edge.X, edge.Z);
            if (!(length > Tolerance) || !double.IsFinite(length)) return false;
            var unit = Scale(edge, 1 / length);
            double along = Subtract(arc.Center, a).Dot(unit);
            var foot = Add(a, Scale(unit, along));
            var offset = Subtract(foot, arc.Center);
            double distance = double.Hypot(offset.X, offset.Z);
            if (distance > arc.Radius) continue;

            double half = Math.Sqrt((arc.Radius - distance) * (arc.Radius + distance));
            if (Hits(along - half) || Hits(along + half)) return false;

            bool Hits(double station)
            {
                if (station < -Tolerance || station > length + Tolerance) return false;
                double angle = Angle(arc, Add(a, Scale(unit, station)));
                return angle >= from && angle <= to;
            }
        }
        return inside;
    }

    private static double Angle(ArcGuide arc, ModelVector3D point)
    {
        var radial = Subtract(point, arc.Center);
        return Math.Atan2(radial.Dot(arc.Tangent), radial.Dot(arc.Start));
    }

    private readonly record struct CrossGuide(ModelVector3D Start, ModelVector3D End, ModelVector3D Axis,
        double Lead, double Run)
    {
        internal ModelVector3D At(double fraction) => Add(Start, Scale(Axis, Lead + fraction * Run));
    }
}
