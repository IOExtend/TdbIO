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
        int count = contour.Count;
        if (contour[0].Position == contour[^1].Position)
            count--;
        if (count < 3 || contour.Any(point => point.Code != 0 || point.Parameters != default || point.Position.Z != 0))
            return null;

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
        var first = contour[0].Position;
        double twiceArea = 0;
        for (int i = 0; i < count; i++)
        {
            ModelVector3D point = contour[i].Position;
            ModelVector3D next = contour[(i + 1) % count].Position;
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

    private static ModelVector3D Offset(ModelVector3D point, ModelVector3D direction, double distance) =>
        new(point.X + direction.X * distance, point.Y + direction.Y * distance, point.Z + direction.Z * distance);

    private static bool IsFinite(ModelVector3D point) =>
        double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z);
}
