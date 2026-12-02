using System.Globalization;

namespace TdbIO.Internal;

internal static class CenteredPlateReader
{
    internal const int PositioningTableKey = 119;
    internal const int PositioningRowSize = 52;

    internal static bool HasCenteredPlateProfile(int type, int subtype, string profile, out double thickness)
    {
        thickness = 0;
        return type == 2 && subtype == 1 && profile.StartsWith("PL", StringComparison.OrdinalIgnoreCase) &&
            double.TryParse(profile.AsSpan(2), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out thickness) &&
            double.IsFinite(thickness) && thickness > 0;
    }

    internal static bool HasSupportedPositioning(ReadOnlySpan<byte> body)
    {
        const int depthModeOffset = 44;
        if (body[sizeof(int)..depthModeOffset].IndexOfAnyExcept((byte)0) >= 0)
            return false;

        int mode = Bytes.I32(body, depthModeOffset);
        float depthOffset = Bytes.F32(body, depthModeOffset + sizeof(int));
        // In these variants the saved contour is already on the positioned midplane.
        return mode switch
        {
            0 or 1 => depthOffset == 0,
            2 => float.IsFinite(depthOffset),
            _ => false,
        };
    }

    internal static ModelPlateGeometry? Read(double thickness, ModelPartFrame frame, IReadOnlyList<GeometryListPoint> contour)
    {
        if (ReadPlanarBoundary(contour) is not { } boundary)
            return null;
        int count = boundary.Count;

        ModelVector3D a = frame.Axes.FirstDirection;
        ModelVector3D b = frame.Axes.SecondDirection;
        var cross = new ModelVector3D(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        double length = double.Hypot(double.Hypot(cross.X, cross.Y), cross.Z);
        if (!double.IsFinite(length) || length == 0)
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
            var center = new ModelVector3D(
                frame.Origin.X + point.X * a.X + point.Y * b.X,
                frame.Origin.Y + point.X * a.Y + point.Y * b.Y,
                frame.Origin.Z + point.X * a.Z + point.Y * b.Z);
            negativeFace[i] = Offset(center, normal, -half);
            positiveFace[i] = Offset(center, normal, half);
            if (!IsFinite(negativeFace[i]) || !IsFinite(positiveFace[i]) || negativeFace[i] == positiveFace[i])
                return null;
        }

        return double.IsFinite(twiceArea) && twiceArea != 0
            ? new ModelPlateGeometry(thickness, normal, negativeFace, positiveFace)
            : null;
    }

    private static List<ModelVector3D>? ReadPlanarBoundary(IReadOnlyList<GeometryListPoint> points)
    {
        const double planeToleranceMm = 1e-8;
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

        var trims = new double[count];
        for (int i = 0; i < count; i++)
        {
            var point = points[i];
            var parameters = point.Parameters;
            if (point.Code == 0 && parameters == default) continue;
            if (point.Code != 10 || parameters.Field256 != parameters.Field296 ||
                parameters.Field376 != 0 || parameters.Field416 != 0 ||
                parameters.Field256 <= 0)
                return null;
            trims[i] = parameters.Field256;
        }

        var boundary = new List<ModelVector3D>(count);
        for (int i = 0; i < count; i++)
        {
            int nextIndex = (i + 1) % count;
            ModelVector3D point = points[i].Position;
            ModelVector3D next = points[nextIndex].Position;
            double length = EdgeLength(point, next);
            if (!double.IsFinite(length) || length <= trims[i] + trims[nextIndex])
                return null;
            if (trims[i] == 0)
            {
                boundary.Add(point with { Z = 0 });
                continue;
            }
            ModelVector3D previous = points[i == 0 ? count - 1 : i - 1].Position;
            boundary.Add(TrimPoint(point, previous, trims[i] / EdgeLength(point, previous)));
            boundary.Add(TrimPoint(point, next, trims[i] / length));
        }
        return boundary;
    }

    private static double EdgeLength(ModelVector3D a, ModelVector3D b) =>
        double.Hypot(b.X - a.X, b.Y - a.Y);

    private static ModelVector3D TrimPoint(ModelVector3D from, ModelVector3D to, double ratio) =>
        new(from.X + (to.X - from.X) * ratio, from.Y + (to.Y - from.Y) * ratio, 0);

    private static ModelVector3D Offset(ModelVector3D point, ModelVector3D direction, double distance) =>
        new(point.X + direction.X * distance, point.Y + direction.Y * distance, point.Z + direction.Z * distance);

    private static bool IsFinite(ModelVector3D point) =>
        double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z);
}
