namespace TdbIO.Internal.Export;

// Shared by the IFC writer and CLI diagnostics, without exposing a format-specific public API.
internal readonly record struct IfcRoundStock(ModelVector3D Origin, ModelVector3D Axis, ModelVector3D Reference,
    double Radius, double? WallThickness, double Depth)
{
    internal static IfcRoundStock? Resolve(ModelPart part, double scale)
    {
        // Match the IFC geometric representation context in the output length unit.
        const double precision = 1e-5;
        if (part.ResolveRoundMemberGeometry() is not { } member) return null;
        double radius = member.Section.OuterDiameter * (scale / 2);
        double inner = member.Section.InnerDiameter * (scale / 2);
        double? wall = member.Section.InnerDiameter == 0 ? null : radius - inner;
        if (!(radius > precision) || !double.IsFinite(radius) ||
            (wall.HasValue && (!(inner > precision) || !(wall.Value > precision))))
            return null;

        var start = Scale(member.StartCenter, scale);
        var end = Scale(member.EndCenter, scale);
        var axis = member.Axis;
        var reference = member.WidthAxis;
        double depth = Distance(start, end);
        if (!Finite(start) || !Finite(end) || !Finite(axis) || !Finite(reference) ||
            !(depth > precision) || !double.IsFinite(depth) ||
            !(Distance(At(start, axis, depth), end) <= precision))
            return null;

        // The local swept profile must also remain representable at the two model-space end centres.
        if (!CapSurvives(start) || !CapSurvives(end)) return null;
        return new(start, axis, reference, radius, wall, depth);

        bool CapSurvives(ModelVector3D center) =>
            RadialSurvives(center, reference, 1) && RadialSurvives(center, reference, -1) &&
            RadialSurvives(center, member.HeightAxis, 1) && RadialSurvives(center, member.HeightAxis, -1);

        bool RadialSurvives(ModelVector3D center, ModelVector3D radial, int sign)
        {
            var outerPoint = At(center, radial, sign * radius);
            if (!Finite(outerPoint) || !(Distance(center, outerPoint) > precision)) return false;
            if (!wall.HasValue) return true;
            var innerPoint = At(center, radial, sign * inner);
            return Finite(innerPoint) && Distance(outerPoint, innerPoint) > precision;
        }

        static bool Finite(ModelVector3D p) => double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z);
        static ModelVector3D Scale(ModelVector3D p, double s) => new(p.X * s, p.Y * s, p.Z * s);
        static ModelVector3D At(ModelVector3D p, ModelVector3D axis, double d) =>
            new(p.X + axis.X * d, p.Y + axis.Y * d, p.Z + axis.Z * d);
        static double Distance(ModelVector3D a, ModelVector3D b) =>
            double.Hypot(double.Hypot(a.X - b.X, a.Y - b.Y), a.Z - b.Z);
    }
}
