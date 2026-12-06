namespace TdbIO.Internal;

internal static class FlaredFootingReader
{
    internal static ModelFlaredFootingGeometry? Read(ObjectRow part, PartAttrRow attributes, string parameters,
        double length, ModelPartFrame? frame, ModelPoint? start, ModelPoint? end, PositioningRow? positioning)
    {
        const double anchorTolerance = 0.002;
        const double axisTolerance = 1e-8;
        if (part is not { Type: 2, Subtype: 0 } || attributes is not { ObjType: 2, FormType: 30, Profile: "PCTRI" } ||
            positioning is not { PlaneCode: 0, DepthCode: 0, Field4: 0, Field8: 0, Field12: 0, Field16: 0,
                Field20: 0, Field24: 0, Field36: 0, Field40: 0, DepthOffset: 0 } position ||
            frame is not { } local || start is not { } first || end is not { } last ||
            !(double.IsFinite(length) && length > 0) ||
            local.Axes.FirstDirection.Unit() is not { } axis || local.Axes.SecondDirection.Unit() is not { } savedHeight ||
            !(Math.Abs(axis.Dot(savedHeight)) <= axisTolerance) || axis.Cross(savedHeight).Unit() is not { } widthAxis)
            return null;

        ReadOnlySpan<char> values = parameters.AsSpan();
        Span<Range> tokens = stackalloc Range[5];
        if (values.Split(tokens, '*') != 4 ||
            !ParametricSectionReader.ReadPositiveNumber(values[tokens[0]], out double width) ||
            !ParametricSectionReader.ReadPositiveNumber(values[tokens[1]], out double height) ||
            !ParametricSectionReader.ReadPositiveNumber(values[tokens[2]], out double flareStart) ||
            !ParametricSectionReader.ReadPositiveNumber(values[tokens[3]], out double flareWidth) ||
            !(flareStart < height && flareWidth < width / 2))
            return null;

        ModelVector3D heightAxis = widthAxis.Cross(axis);
        var origin = local.Origin;
        var firstPoint = new ModelVector3D(first.X, first.Y, first.Z);
        var lastPoint = new ModelVector3D(last.X, last.Y, last.Z);
        // K10 stores the positioned section centre. Check the K13 references against K119 and keep the K10 placement.
        if (!(Distance(origin, At(firstPoint, heightAxis, position.PlaneOffset)) <= anchorTolerance &&
              Distance(lastPoint, At(firstPoint, axis, length)) <= anchorTolerance))
            return null;

        double bottom = -height / 2;
        double top = height / 2;
        double flare = bottom + flareStart;
        double halfWidth = width / 2;
        double topWidth = halfWidth - flareWidth;
        // Walk from the wide base up the first flank and back along the opposite flank.
        ModelVector3D[] near = [Point(bottom, -halfWidth), Point(flare, -halfWidth), Point(top, -topWidth),
            Point(top, topWidth), Point(flare, halfWidth), Point(bottom, halfWidth)];
        ModelVector3D[] far = near.Select(vertex => At(vertex, axis, length)).ToArray();
        return near.All(IsFinite) && far.All(IsFinite) ? new(axis, near, far) : null;

        ModelVector3D Point(double y, double z) => At(At(origin, heightAxis, y), widthAxis, z);
    }

    private static bool IsFinite(ModelVector3D v) => double.IsFinite(v.X) && double.IsFinite(v.Y) && double.IsFinite(v.Z);

    private static double Distance(ModelVector3D a, ModelVector3D b) =>
        double.Hypot(double.Hypot(a.X - b.X, a.Y - b.Y), a.Z - b.Z);

    private static ModelVector3D At(ModelVector3D origin, ModelVector3D direction, double distance) =>
        new(origin.X + direction.X * distance, origin.Y + direction.Y * distance, origin.Z + direction.Z * distance);
}
