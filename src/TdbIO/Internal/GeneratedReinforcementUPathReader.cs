namespace TdbIO.Internal;

internal static class GeneratedReinforcementUPathReader
{
    private const double Tolerance = 1e-6;

    internal static ModelReinforcementBarGeometry? Read(ModelGeneratedReinforcementGroup group, ReinforcementCatalog? catalog)
    {
        if (catalog is null || group is not
            {
                StoredBounds: { } bounds,
                StoredPlaneOperationCount: 0,
                Source:
                {
                    StoredPlaneOperationCount: 0,
                    StoredSubtype9Definition:
                    {
                        StoredFrame: { } frame,
                        Attributes: { Text12: { } grade, Text16: { } size, Field24: > 0 and var radius },
                        Elements12: [{ Points: [var guideStart, var guideEnd], StoredSettings:
                            { Field20: 0 or 1, Field24: 1, Values: [_, _, var spacing, ..] } }],
                    } definition,
                },
            } || !catalog.TryGetActualDiameter(grade, size, out double diameter) ||
            definition.Elements8.Count < 3 || !Near(frame.AxisX.Dot(frame.AxisY), 0) ||
            !ReinforcementContourSectionReader.IsStraightVertex(guideStart) ||
            !ReinforcementContourSectionReader.IsStraightVertex(guideEnd))
            return null;

        var min = bounds.Min;
        var max = bounds.Max;
        var start = guideStart.Position;
        var end = guideEnd.Position;
        int count = group.Members.Count;
        double span = max.X - min.X;
        if (count < 2 || !(spacing > Tolerance && double.IsFinite(spacing)) ||
            !(span > (count - 2) * spacing + Tolerance && span <= (count - 1) * spacing + Tolerance) ||
            !(max.Y - min.Y > Tolerance) || min.X < start.X - Tolerance || max.X > end.X + Tolerance ||
            !Near(start.Y, end.Y) || !Near(start.Z, end.Z))
            return null;

        var faces = definition.Elements8;
        foreach (var face in faces)
            if (face is not { LegFacePlacement: { Layer: 1, Reversed: false }, Points.Count: >= 4 } ||
                face.Points.Any(point => !ReinforcementContourSectionReader.IsStraightVertex(point)))
                return null;

        var low = faces[0].Points!;
        var high = faces[^1].Points!;
        if (low[0].Position.Y > high[0].Position.Y)
            (low, high) = (high, low);
        double lowY = low[0].Position.Y;
        double highY = high[0].Position.Y;
        double inset = min.Y - lowY;
        if (!(inset >= -Tolerance && Near(inset, highY - max.Y)) ||
            low.Any(p => !Near(p.Position.Y, lowY)) || high.Any(p => !Near(p.Position.Y, highY)) ||
            ReadSection(low, min.X, max.X, sortByHeight: true) is not { } a ||
            ReadSection(high, min.X, max.X, sortByHeight: true) is not { } b ||
            !Near(a.LowerFirst.Z, b.LowerFirst.Z) || !Near(a.LowerLast.Z, b.LowerLast.Z) ||
            !Near(a.UpperFirst.Z, b.UpperFirst.Z) || !Near(a.UpperLast.Z, b.UpperLast.Z))
            return null;

        bool? webBelow = null;
        for (int i = 1; i < faces.Count - 1; i++)
        {
            var points = faces[i].Points!;
            if (points.Max(p => p.Position.X) <= min.X + Tolerance ||
                points.Min(p => p.Position.X) >= max.X - Tolerance)
                continue;
            if (webBelow.HasValue || ReadSection(points, min.X, max.X, sortByHeight: false) is not { } web ||
                !Near(web.LowerFirst.Y, lowY) || !Near(web.UpperFirst.Y, highY) ||
                !Near(web.LowerLast.Y, lowY) || !Near(web.UpperLast.Y, highY) ||
                !Near(web.LowerFirst.Z, web.UpperFirst.Z) || !Near(web.LowerLast.Z, web.UpperLast.Z))
                return null;
            if (Near(web.LowerFirst.Z, a.LowerFirst.Z) && Near(web.LowerLast.Z, a.LowerLast.Z))
                webBelow = true;
            else if (Near(web.UpperFirst.Z, a.UpperFirst.Z) && Near(web.UpperLast.Z, a.UpperLast.Z))
                webBelow = false;
            else
                return null;
        }
        if (webBelow is not bool below) return null;

        double rise = a.LowerLast.Z - a.LowerFirst.Z;
        double lowerZ = min.Z - Math.Min(0, rise);
        double upperZ = max.Z - Math.Max(0, rise);
        if (!Near(rise, a.UpperLast.Z - a.UpperFirst.Z) || !(upperZ - lowerZ > Tolerance) ||
            !(below ? Near(upperZ, a.UpperFirst.Z) : Near(lowerZ, a.LowerFirst.Z)))
            return null;

        // The free leg ends coincide with the open edge. The saved extent determines the offset web.
        double tips = below ? upperZ : lowerZ;
        double webZ = below ? lowerZ : upperZ;
        ModelVector3D[] corners =
        [
            frame.ToModelPoint(new(min.X, min.Y, tips)), frame.ToModelPoint(new(min.X, min.Y, webZ)),
            frame.ToModelPoint(new(min.X, max.Y, webZ)), frame.ToModelPoint(new(min.X, max.Y, tips)),
        ];
        if (ReinforcementBendPath.CreatePlainPolyline(corners, radius + diameter / 2) is not { } path)
            return null;

        var offsetFrame = frame with { Origin = default };
        var step = offsetFrame.ToModelPoint(new ModelVector3D(spacing, 0, rise * (spacing / span)));
        var last = offsetFrame.ToModelPoint(new ModelVector3D(span, 0, rise));
        if (!Finite(step) || !Finite(last) || corners.Any(corner => !Finite(new(corner.X + last.X, corner.Y + last.Y, corner.Z + last.Z))))
            return null;

        return new(grade, size, diameter, path, new(count, default, step, step, last));
    }

    internal static Section? ReadSection(IReadOnlyList<GeometryListPoint> points, double minX, double maxX, bool sortByHeight)
    {
        Span<ModelVector3D> first = stackalloc ModelVector3D[2];
        Span<ModelVector3D> last = stackalloc ModelVector3D[2];
        double centre = minX + (maxX - minX) / 2;
        int edges = 0;
        for (int i = 0; i < points.Count; i++)
        {
            var a = points[i].Position;
            var b = points[(i + 1) % points.Count].Position;
            if (a.X > b.X) (a, b) = (b, a);
            if (!(a.X <= centre && centre < b.X)) continue;
            if (edges == 2 || minX < a.X - Tolerance || maxX > b.X + Tolerance) return null;
            first[edges] = AtX(a, b, minX);
            last[edges++] = AtX(a, b, maxX);
        }
        if (edges != 2) return null;
        if ((sortByHeight ? first[0].Z > first[1].Z : first[0].Y > first[1].Y))
            return new(first[1], last[1], first[0], last[0]);
        return new(first[0], last[0], first[1], last[1]);
    }

    private static ModelVector3D AtX(ModelVector3D a, ModelVector3D b, double x)
    {
        double fraction = (x - a.X) / (b.X - a.X);
        return new(x, a.Y + (b.Y - a.Y) * fraction, a.Z + (b.Z - a.Z) * fraction);
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= Tolerance;
    private static bool Finite(ModelVector3D v) => double.IsFinite(v.X) && double.IsFinite(v.Y) && double.IsFinite(v.Z);

    internal readonly record struct Section(ModelVector3D LowerFirst, ModelVector3D LowerLast,
        ModelVector3D UpperFirst, ModelVector3D UpperLast);
}
