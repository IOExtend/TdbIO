namespace TdbIO.Internal.Export;

// Shared by the IFC writer and CLI diagnostics, without exposing a format-specific public API.
internal readonly record struct IfcRoundStock(ModelVector3D Origin, ModelVector3D Axis, ModelVector3D Reference,
    double Radius, double? WallThickness, double Depth)
{
    internal static IfcRoundStock? Resolve(ModelPart part, bool metres) => Resolve(part, metres, out _);

    internal static IfcRoundStock? Resolve(ModelPart part, bool metres, out bool stationMismatch)
    {
        stationMismatch = false;
        // Match the IFC geometric representation context in the output length unit.
        const double precision = 1e-5;
        if (part.ResolveRoundMemberGeometry() is not { } member ||
            part.StartPoint is not { } nativeStart || part.EndPoint is not { } nativeEnd) return null;
        double scale = metres ? 0.001 : 1.0;
        double radius = member.Section.OuterDiameter * (scale / 2);
        double inner = member.Section.InnerDiameter * (scale / 2);
        double? wall = member.Section.InnerDiameter == 0 ? null : radius - inner;
        if (!(radius > precision) || !double.IsFinite(radius) ||
            (wall.HasValue && (!(inner > precision) || !(wall.Value > precision))))
            return null;

        // Divide metre coordinates by 1000 rather than multiplying by the inexact 0.001 factor so parts
        // sharing a native station round that placement coordinate to the same value.
        var start = Place(member.StartCenter);
        var axis = member.Axis;
        var reference = member.WidthAxis;
        // The intrinsic length is the original displacement, not the difference of two separately
        // scaled (and possibly rounded) model-space coordinates. Round stock has no axial offsets.
        double depth = double.Hypot(double.Hypot(nativeEnd.X - nativeStart.X, nativeEnd.Y - nativeStart.Y),
            nativeEnd.Z - nativeStart.Z) * scale;
        var end = At(start, axis, depth);
        if (!Finite(start) || !Finite(end) || !Finite(axis) || !Finite(reference) ||
            !(depth > precision) || !double.IsFinite(depth))
            return null;

        // The local swept profile and the length between its caps must survive placement in model space.
        if (!CapSurvives(start) || !CapSurvives(end) || !CapsStaySeparate()) return null;
        // Preserve the intrinsic depth, but do not emit a sweep that would miss the position used
        // by another part starting at the same native station.
        var station = Place(member.EndCenter);
        stationMismatch = !(double.Hypot(double.Hypot(end.X - station.X, end.Y - station.Y),
            end.Z - station.Z) <= precision);
        if (stationMismatch) return null;
        return new(start, axis, reference, radius, wall, depth);

        bool CapsStaySeparate()
        {
            // Matching points of the two rims must not round together, even when the cap centres differ.
            var height = member.HeightAxis;
            return double.Hypot(double.Hypot(
                Clearance(start.X, end.X, axis.X, reference.X, height.X),
                Clearance(start.Y, end.Y, axis.Y, reference.Y, height.Y)),
                Clearance(start.Z, end.Z, axis.Z, reference.Z, height.Z)) > precision;
        }

        double Clearance(double from, double to, double axisDirection, double widthDirection, double heightDirection)
        {
            double radialExtent = radius * double.Hypot(widthDirection, heightDirection);
            double axialOffset = axisDirection * depth;
            // Some readers combine axial and radial terms before applying the model translation.
            // Only use the centre spacing if neither evaluation order can move a rim off its centre.
            if (RoundsToCentre(from, radialExtent) && RoundsToCentre(to, radialExtent) &&
                from + (axialOffset - radialExtent) == to && from + (axialOffset + radialExtent) == to)
                return Math.Abs(to - from);
            double error = CoordinateError(Math.Max(Math.Abs(from), Math.Abs(to)), radialExtent);
            return Math.Max(0, Math.Abs(axialOffset) - error);
        }

        bool CapSurvives(ModelVector3D center)
        {
            // Bound the rounding of any radial point, not just the four axis extrema. Two
            // distinct points may each round towards the other. Allow two spacings per
            // varying coordinate to cover evaluation of the radial component and addition.
            var height = member.HeightAxis;
            double error = double.Hypot(double.Hypot(
                CoordinateError(center.X, radius * double.Hypot(reference.X, height.X)),
                CoordinateError(center.Y, radius * double.Hypot(reference.Y, height.Y))),
                CoordinateError(center.Z, radius * double.Hypot(reference.Z, height.Z)));
            double separation = wall ?? radius;
            return separation - error > precision;
        }

        double CoordinateError(double center, double radialExtent)
        {
            if (radialExtent == 0) return 0;
            double bound = Math.Abs(center) + radialExtent;
            return double.IsFinite(bound) ? 2 * (Math.BitIncrement(bound) - bound) : double.PositiveInfinity;
        }

        // A rounded cap rim coordinate spans centre ± radialExtent; both ends returning the centre means
        // the radial contribution cannot change that written coordinate.
        static bool RoundsToCentre(double center, double radialExtent) =>
            center - radialExtent == center && center + radialExtent == center;

        ModelVector3D Place(ModelVector3D p) => metres
            ? new(p.X / 1000, p.Y / 1000, p.Z / 1000)
            : p;

        static bool Finite(ModelVector3D p) => double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z);
        static ModelVector3D At(ModelVector3D p, ModelVector3D axis, double d) =>
            new(p.X + axis.X * d, p.Y + axis.Y * d, p.Z + axis.Z * d);
    }
}
