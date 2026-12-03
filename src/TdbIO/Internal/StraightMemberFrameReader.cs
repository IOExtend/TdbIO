namespace TdbIO.Internal;

internal static class StraightMemberFrameReader
{
    internal static ModelRectangularMemberGeometry? ReadRectangle(ModelPart part)
    {
        if (part is not { RectangularSection: { } section, RectangularSectionPlacement: { } placement } ||
            Read(part, placement.StartOffset, placement.EndOffset, placement.HeightOffset, placement.WidthOffset) is not { } frame)
            return null;

        return new(section, frame.Start, frame.End, frame.Axis, frame.HeightAxis, frame.WidthAxis);
    }

    internal static ModelRectangularMemberGeometry? ReadRectangularCut(ModelPart part)
    {
        const double toolFrameTolerance = 0.001;
        if (part is not { Type: 11, Subtype: 0, StartPoint: { } start, EndPoint: { } end, LocalFrame: { } local,
                RectangularSection: { } section, RectangularSectionPlacement: { } placement } ||
            Read(start, end, local.Axes, placement.StartOffset, placement.EndOffset, placement.HeightOffset,
                placement.WidthOffset, toolFrameTolerance) is not { } frame ||
            !(double.Hypot(double.Hypot(frame.Start.X - local.Origin.X, frame.Start.Y - local.Origin.Y),
                frame.Start.Z - local.Origin.Z) <= toolFrameTolerance))
            return null;

        return new(section, frame.Start, frame.End, frame.Axis, frame.HeightAxis, frame.WidthAxis);
    }

    internal static ModelAngleMemberGeometry? ReadAngle(ModelPart part)
    {
        if (part is not { AngleSection: { } section, AngleSectionPlacement: { } placement } ||
            Read(part, placement.StartOffset, placement.EndOffset, placement.HeightOffset, placement.WidthOffset) is not { } frame)
            return null;

        return new(section, frame.Start, frame.End, frame.Axis, frame.HeightAxis, frame.WidthAxis);
    }

    internal static ModelISectionMemberGeometry? ReadISection(ModelPart part, ProfileCatalogDocument? catalog)
    {
        if (part is not { ISectionPlacement: { } placement, TaperedISection: null } ||
            catalog is null || !catalog.TryGetParallelISection(part.Profile, out var section) ||
            Read(part, 0, 0, placement.HeightFactor * section.Height, placement.WidthFactor * section.Width) is not { } frame)
            return null;

        return new(section, frame.Start, frame.End, frame.Axis, frame.HeightAxis, frame.WidthAxis);
    }

    internal static ModelRoundMemberGeometry? ReadRound(ModelPart part, ProfileCatalogDocument? catalog)
    {
        var section = part.RoundSection;
        if (section is null && catalog is not null && catalog.TryGetCircularHollowSection(part.Profile, out var circular))
            section = circular;
        if (section is not { } round || !double.IsFinite(round.OuterDiameter) ||
            !(round.OuterDiameter > round.InnerDiameter && round.InnerDiameter >= 0))
            return null;

        double widthOffset = 0;
        if (round.InnerDiameter == 0 && part.RoundSectionDepthOffset is { } depth)
        {
            if (!double.IsFinite(depth))
                return null;
            widthOffset = depth;
        }
        else if (part.ISectionPlacement is not { HeightFactor: 0, WidthFactor: 0 })
            return null;

        return Read(part, 0, 0, 0, widthOffset) is { } frame
            ? new(round, frame.Start, frame.End, frame.Axis, frame.HeightAxis, frame.WidthAxis)
            : null;
    }

    internal static ModelChannelMemberGeometry? ReadChannel(ModelPart part, ProfileCatalogDocument? catalog)
    {
        if (part.ChannelSectionPlacement is not { } placement ||
            catalog is null || !catalog.TryGetParallelChannel(part.Profile, out var section) ||
            Read(part, 0, 0, placement.HeightFactor * section.Height, 0) is not { } frame)
            return null;

        return new(section, frame.Start, frame.End, frame.Axis, frame.HeightAxis, frame.WidthAxis);
    }

    internal static ModelRectangularHollowMemberGeometry? ReadRectangularHollow(ModelPart part, ProfileCatalogDocument? catalog)
    {
        if (part.ISectionPlacement is not { HeightFactor: 0, WidthFactor: 0 } ||
            catalog is null || !catalog.TryGetRectangularHollowSection(part.Profile, out var section) ||
            ReadReferenceFrame(part) is not { } frame)
            return null;

        return new(section, frame.Start, frame.End, frame.Axis, frame.HeightAxis, frame.WidthAxis);
    }

    internal static IReadOnlyDictionary<int, ModelRoundExtension> ReadRoundExtensions(IReadOnlyList<ModelPart> parts)
    {
        var owners = parts.SelectMany(part => part.GeometryOperations)
            .Where(operation => operation.Relation.Type == 38).ToLookup(operation => operation.Operand.Id);
        var result = new Dictionary<int, ModelRoundExtension>();
        foreach (var part in parts)
        {
            if (part.GeometryOperations is [var operation] && operation.Relation.Type == 38 &&
                owners[operation.Operand.Id].Count() == 1 && ReadRoundExtension(part, operation.Operand) is { } extension)
                result.Add(part.Id, extension);
        }
        return result.AsReadOnly();
    }

    private static ModelRoundExtension? ReadRoundExtension(ModelPart part, ModelPart operand)
    {
        if (part is not { IsCuttingOperand: false, PlaneOperations.Count: 0, RoundSection: { InnerDiameter: 0 } section,
                ISectionPlacement: { HeightFactor: 0, WidthFactor: 0 } } ||
            operand is not { Type: 38, Subtype: 0, IsCuttingOperand: false, PlaneOperations.Count: 0,
                GeometryOperations.Count: 0, StartPoint: { } start, EndPoint: { } end, LocalFrame: { } local,
                RoundSection: { InnerDiameter: 0 } tip, ISectionPlacement: { HeightFactor: 0, WidthFactor: 0 } } ||
            !(tip.OuterDiameter > 0 && section.OuterDiameter > tip.OuterDiameter && double.IsFinite(section.OuterDiameter)) ||
            Read(part, 0, 0, 0, 0) is not { } body || Read(start, end, local.Axes, 0, 0, 0, 0) is not { } added)
            return null;

        const double jointTolerance = 1e-6;
        var origin = new ModelVector3D(local.Origin.X, local.Origin.Y, local.Origin.Z);
        var delta = Difference(added.End, body.End);
        double length = delta.Dot(body.Axis);
        var axialEnd = new ModelVector3D(body.End.X + body.Axis.X * length,
            body.End.Y + body.Axis.Y * length, body.End.Z + body.Axis.Z * length);
        if (!(length > 0 && Close(added.Start, origin) && Close(added.Start, body.End) && Close(added.End, axialEnd)))
            return null;

        return new(operand.Id, body.Start, body.End, axialEnd, body.Axis, body.WidthAxis, body.HeightAxis,
            section.OuterDiameter / 2, tip.OuterDiameter / 2);

        static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        static bool Close(ModelVector3D a, ModelVector3D b)
        {
            var delta = Difference(a, b);
            return delta.Dot(delta) <= jointTolerance * jointTolerance;
        }
    }

    private static PlacedFrame? Read(ModelPart part, double startOffset, double endOffset, double heightOffset, double widthOffset)
    {
        if (part is not { Type: 2, Subtype: 0, StartPoint: { } start, EndPoint: { } end, LocalFrame.Axes: { } axes })
            return null;

        return Read(start, end, axes, startOffset, endOffset, heightOffset, widthOffset);
    }

    private static PlacedFrame? Read(ModelPoint start, ModelPoint end, CoordsysAxesRow axes,
        double startOffset, double endOffset, double heightOffset, double widthOffset, double referenceEndTolerance = 0)
    {
        var direction = new ModelVector3D(end.X - start.X, end.Y - start.Y, end.Z - start.Z);
        if (direction.Unit() is not { } along || axes.FirstDirection.Unit() is not { } savedAlong ||
            axes.SecondDirection.Unit() is not { } savedHeight)
            return null;

        const double directionTolerance = 1e-8;
        const double minimumLength = 0.001;
        double length = direction.Dot(along);
        if (!(length >= minimumLength))
            return null;

        if (!(along.Dot(savedAlong) >= 1 - directionTolerance) || !(Math.Abs(along.Dot(savedHeight)) <= directionTolerance))
        {
            // A straight cutting operand can store a reference end just off the saved extrusion axis.
            length = direction.Dot(savedAlong);
            var axial = new ModelVector3D(savedAlong.X * length, savedAlong.Y * length, savedAlong.Z * length);
            if (!(referenceEndTolerance > 0 && length >= minimumLength &&
                  double.Hypot(double.Hypot(direction.X - axial.X, direction.Y - axial.Y), direction.Z - axial.Z) <= referenceEndTolerance &&
                  Math.Abs(savedAlong.Dot(savedHeight)) <= directionTolerance))
                return null;
            end = end with { X = start.X + axial.X, Y = start.Y + axial.Y, Z = start.Z + axial.Z };
            along = savedAlong;
        }

        if (!(length + endOffset - startOffset >= minimumLength) ||
            along.Cross(savedHeight).Unit() is not { } widthAxis)
            return null;

        var heightAxis = along.Cross(widthAxis);
        return new(Place(start, startOffset), Place(end, endOffset), along, heightAxis, widthAxis);

        ModelVector3D Place(ModelPoint point, double alongOffset) => new(
            point.X + widthAxis.X * widthOffset - heightAxis.X * heightOffset + along.X * alongOffset,
            point.Y + widthAxis.Y * widthOffset - heightAxis.Y * heightOffset + along.Y * alongOffset,
            point.Z + widthAxis.Z * widthOffset - heightAxis.Z * heightOffset + along.Z * alongOffset);
    }

    internal static PlacedFrame? ReadReferenceFrame(ModelPart part) => Read(part, 0, 0, 0, 0);

    internal readonly record struct PlacedFrame(
        ModelVector3D Start, ModelVector3D End, ModelVector3D Axis, ModelVector3D HeightAxis, ModelVector3D WidthAxis);
}
