namespace TdbIO.Internal;

internal static class BentPlateReader
{
    // The K13 anchor and the world-space K36 offsets are rounded independently.
    internal const double AnchorTolerance = 0.001;
    private const double AxisTolerance = 1e-8;

    internal static (ModelBentPlateGeometry? Geometry, bool HasOverlappingFold) Read(ObjectRow part,
        PartAttrRow attributes, string parameters,
        ModelPartFrame? frame, ModelPartGeometry? geometry, PositioningRow? positioning, ModelPoint? start, ModelPoint? end)
    {
        if (part is not { Type: 2, Subtype: 2 } || attributes is not { ObjType: 2, FormType: 4, Profile: "BPL" } ||
            positioning is not { DepthCode: 2, DepthOffset: 0 } row || !row.HasZeroNonDepthFields(planeCode: 0) ||
            ParametricSectionReader.ReadRectangleDimensions(parameters, allowX: true) is not { } size ||
            frame is not { } basis || start is not { } first || end is not { } last ||
            geometry is not { Root.KindCode: 3, Points: [{ Code: 0, Parameters: (0, 0, 0, 0) } a,
                { Code: 0, Parameters: (0, 0, 0, 0) } b, { Code: 0, Parameters: (0, 0, 0, 0) } c] } ||
            basis.Axes.FirstDirection.Unit() is not { } x || basis.Axes.SecondDirection.Unit() is not { } widthAxis ||
            !(Math.Abs(x.Dot(widthAxis)) <= AxisTolerance))
            return default;

        var startPoint = new ModelVector3D(first.X, first.Y, first.Z);
        var endPoint = new ModelVector3D(last.X, last.Y, last.Z);
        if (!Near(a.Position, default) || !Near(Add(startPoint, b.Position), endPoint))
            return default;

        var firstLeg = Subtract(b.Position, a.Position);
        var secondLeg = Subtract(c.Position, b.Position);
        if (firstLeg.Unit() is not { } firstDirection ||
            !(firstDirection.Dot(x) >= 1 - AxisTolerance) ||
            !(Math.Abs(firstLeg.Dot(widthAxis)) <= AnchorTolerance && Math.Abs(secondLeg.Dot(widthAxis)) <= AnchorTolerance) ||
            widthAxis.Cross(x).Unit() is not { } firstInward)
            return default;

        // Remove the rounding component along the width so both side profiles are planar.
        if (Subtract(secondLeg, Scale(widthAxis, secondLeg.Dot(widthAxis))).Unit() is not { } outgoing ||
            !(outgoing.Dot(firstInward) > AxisTolerance) || widthAxis.Cross(outgoing).Unit() is not { } secondInward)
            return default;

        double thickness = size.Height;
        var outerStart = Add(startPoint, a.Position);
        if (!Near(Add(outerStart, Scale(firstInward, thickness / 2)), basis.Origin))
            return default;

        var outerBend = Add(outerStart, Scale(x, firstLeg.Dot(x)));
        var outerEnd = Add(outerBend, Scale(outgoing, secondLeg.Dot(outgoing)));

        // The inner miter is the intersection of the two paths offset by the plate thickness.
        double miterDenominator = 1 + firstInward.Dot(secondInward);
        if (!(miterDenominator > AxisTolerance))
            return default;
        var innerStart = Add(outerStart, Scale(firstInward, thickness));
        var innerBend = Add(outerBend, Scale(Add(firstInward, secondInward), thickness / miterDenominator));
        var innerEnd = Add(outerEnd, Scale(secondInward, thickness));
        double firstInnerLength = Subtract(innerBend, innerStart).Dot(x);
        double secondInnerLength = Subtract(innerEnd, innerBend).Dot(outgoing);
        if (!double.IsFinite(firstInnerLength) || !double.IsFinite(secondInnerLength) || firstInnerLength <= AnchorTolerance)
            return default;
        if (secondInnerLength < -AnchorTolerance)
            return (null, true);
        if (secondInnerLength <= AnchorTolerance)
            return default;

        var halfWidth = Scale(widthAxis, size.Width / 2);
        ModelVector3D[] outline = [outerStart, outerBend, outerEnd, innerEnd, innerBend, innerStart];
        var section = new ModelPlateGeometry(size.Width, widthAxis,
            outline.Select(p => Subtract(p, halfWidth)).ToArray(), outline.Select(p => Add(p, halfWidth)).ToArray());
        return (new(section, new(thickness, Scale(firstInward, -1), Face(innerStart, innerBend), Face(outerStart, outerBend)),
            new(thickness, Scale(secondInward, -1), Face(innerBend, innerEnd), Face(outerBend, outerEnd))), false);

        ModelVector3D[] Face(ModelVector3D from, ModelVector3D to) =>
            [Subtract(from, halfWidth), Subtract(to, halfWidth), Add(to, halfWidth), Add(from, halfWidth)];
    }

    private static bool Near(ModelVector3D a, ModelVector3D b)
    {
        var difference = Subtract(a, b);
        return difference.Dot(difference) <= AnchorTolerance * AnchorTolerance;
    }

    private static ModelVector3D Add(ModelVector3D a, ModelVector3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    private static ModelVector3D Subtract(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static ModelVector3D Scale(ModelVector3D vector, double scale) => new(vector.X * scale, vector.Y * scale, vector.Z * scale);
}
