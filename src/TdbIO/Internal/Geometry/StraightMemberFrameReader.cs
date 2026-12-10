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

    internal static bool ConfirmsRectanglePlacement(ModelPartFrame? stored, ModelPoint? start, ModelPoint? end,
        ModelRectangularSectionPlacement placement) =>
        stored is { } local && start is { } first && end is { } last &&
        Read(first, last, local.Axes, placement.StartOffset, placement.EndOffset,
            placement.HeightOffset, placement.WidthOffset) is { } frame &&
        Distance(frame.Start, local.Origin) <= 0.001;

    internal static ModelRectangularMemberGeometry? ReadRectangularCut(ModelPart part)
    {
        if (part is not { RectangularSection: { } section, RectangularSectionPlacement: { } placement } ||
            ReadStraightCutFrame(part, placement.StartOffset, placement.EndOffset, placement.HeightOffset,
                placement.WidthOffset) is not { } frame)
            return null;

        return new(section, frame.Start, frame.End, frame.Axis, frame.HeightAxis, frame.WidthAxis);
    }

    internal static ModelRoundMemberGeometry? ReadRoundCut(ModelPart part)
    {
        if (part is not { RoundSection: { InnerDiameter: 0 } section, HasDefaultPositioning: true } ||
            !double.IsFinite(section.OuterDiameter) || section.OuterDiameter <= 0 ||
            ReadStraightCutFrame(part, 0, 0, 0, 0) is not { } frame)
            return null;

        return new(section, frame.Start, frame.End, frame.Axis, frame.HeightAxis, frame.WidthAxis);
    }

    private static PlacedFrame? ReadStraightCutFrame(ModelPart part, double startOffset, double endOffset,
        double heightOffset, double widthOffset)
    {
        const double toolFrameTolerance = 0.001;
        if (part is not { Type: 11, Subtype: 0, StartPoint: { } start, EndPoint: { } end, LocalFrame: { } local } ||
            Read(start, end, local.Axes, startOffset, endOffset, heightOffset, widthOffset, toolFrameTolerance) is not { } frame ||
            !(double.Hypot(double.Hypot(frame.Start.X - local.Origin.X, frame.Start.Y - local.Origin.Y),
                frame.Start.Z - local.Origin.Z) <= toolFrameTolerance))
            return null;

        return frame;
    }

    internal static ModelAngleMemberGeometry? ReadAngle(ModelPart part)
    {
        if (part is not { AngleSection: { } section, AngleSectionPlacement: { } placement } ||
            Read(part, placement.StartOffset, placement.EndOffset, placement.HeightOffset, placement.WidthOffset) is not { } frame)
            return null;

        return new(section, frame.Start, frame.End, frame.Axis, frame.HeightAxis, frame.WidthAxis);
    }

    internal static ModelAngleProfileGeometry? ReadAngleProfile(ModelPart part, ProfileCatalogDocument? catalog)
    {
        var member = ReadAngle(part);
        if (catalog is not null && catalog.TryGetAngleSection(part.Profile, out var angle))
        {
            if (!part.AngleSection.HasValue)
                member = ReadFixedAngle(part, angle.Section);
            if (member is { } fixedOrParametric && fixedOrParametric.Section == angle.Section)
                return new(fixedOrParametric, angle.RootRadius, angle.ToeRadius, true);
        }

        return member is { ParametricRootRadius: { } root } parametric ? new(parametric, root, 0, false) : null;
    }

    private static ModelAngleMemberGeometry? ReadFixedAngle(ModelPart part, ModelAngleSection section)
    {
        if (part.LocalFrame is not { } local || !double.IsFinite(part.Length) || part.Length < 0.001 ||
            ParametricSectionReader.ReadAnglePlacement(part.StoredPositioning, allowExtendedEnds: true) is not { } position ||
            Read(part, position.StartOffset, position.EndOffset, position.HeightOffset, position.WidthOffset) is not { } frame)
            return null;

        // Catalog angles store the envelope centre in the local frame. The positioning record locates the outside corner.
        var corner = frame.At(local.Origin, -section.Width / 2, section.Height / 2);
        var end = new ModelVector3D(corner.X + part.Length * frame.Axis.X, corner.Y + part.Length * frame.Axis.Y,
            corner.Z + part.Length * frame.Axis.Z);
        if (!Agrees(corner, frame.Start, position.StartOffset) || !Agrees(end, frame.End, position.EndOffset))
            return null;

        return new(section, corner, end, frame.Axis, frame.HeightAxis, frame.WidthAxis);

        bool Agrees(ModelVector3D a, ModelVector3D b, double axialOffset)
        {
            // The three offsets are quantized independently before storage as single-precision values.
            var difference = new ModelVector3D(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            return Math.Abs(difference.Dot(frame.Axis)) <= OffsetTolerance(axialOffset) &&
                Math.Abs(difference.Dot(frame.HeightAxis)) <= OffsetTolerance(position.HeightOffset) &&
                Math.Abs(difference.Dot(frame.WidthAxis)) <= OffsetTolerance(position.WidthOffset);
        }

        static double OffsetTolerance(double offset)
        {
            float stored = (float)Math.Abs(offset);
            float next = MathF.BitIncrement(stored);
            double spacing = float.IsFinite(next) ? (double)next - stored : stored - (double)MathF.BitDecrement(stored);
            return 0.001 + spacing / 2;
        }
    }

    internal static ModelISectionMemberGeometry? ReadISection(ModelPart part, ProfileCatalogDocument? catalog)
    {
        if (part is not { ISectionPlacement: { } placement, TaperedISection: null, LocalFrame.Origin: var center } ||
            catalog is null || !catalog.TryGetParallelISection(part.Profile, out var section) ||
            Read(part, 0, 0, placement.HeightFactor * section.Height, placement.WidthFactor * section.Width) is not { } frame)
            return null;

        // Depth code 1 locates the reference on the negative width face. K10 stores the section center.
        if (part.StoredPositioning is { DepthCode: 1 } && !(Distance(frame.Start, center) <= 0.001))
            return null;

        return new(section, frame.Start, frame.End, frame.Axis, frame.HeightAxis, frame.WidthAxis);
    }

    internal static ModelISectionMemberGeometry? ReadISectionCut(ModelPart part, ProfileCatalogDocument? catalog)
    {
        if (part is not { HasDefaultPositioning: true, GeometryOperations.Count: 0 } ||
            catalog is null || !catalog.TryGetParallelISection(part.Profile, out var section) ||
            ReadStraightCutFrame(part, 0, 0, 0, 0) is not { } frame ||
            part.StoredPlaneOperationCount != part.PlaneOperations.Count ||
            part.PlaneOperations.Any(plane => !plane.IsFitting || Math.Abs(plane.Normal.Dot(frame.Axis)) < 1 - 1e-10) ||
            SectionEndFittingReader.Assign(part, frame) is not { } fits ||
            part.PlaneOperations.Count != (fits.Start is null ? 0 : 1) + (fits.End is null ? 0 : 1))
            return null;

        var start = Fit(frame.Start, fits.Start);
        var end = Fit(frame.End, fits.End);
        double length = new ModelVector3D(end.X - start.X, end.Y - start.Y, end.Z - start.Z).Dot(frame.Axis);
        return double.IsFinite(length) && length >= 0.001
            ? new(section, start, end, frame.Axis, frame.HeightAxis, frame.WidthAxis)
            : null;

        ModelVector3D Fit(ModelVector3D point, ModelPlaneOperation? plane)
        {
            if (plane is null) return point;
            var delta = new ModelVector3D(plane.Origin.X - point.X, plane.Origin.Y - point.Y, plane.Origin.Z - point.Z);
            double shift = delta.Dot(plane.Normal) / frame.Axis.Dot(plane.Normal);
            return new(point.X + shift * frame.Axis.X, point.Y + shift * frame.Axis.Y, point.Z + shift * frame.Axis.Z);
        }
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
            catalog is null || !catalog.TryGetChannelSection(part.Profile, out var section) ||
            Read(part, 0, 0, placement.HeightFactor * section.Height, 0) is not { } frame)
            return null;

        // An MC frame stores the centre of the section envelope; the reference is on the outside web face.
        if (section.FlangeSlope > 0 && (part.LocalFrame is not { } local ||
            !(Distance(frame.At(frame.Start, section.Width / 2, 0), local.Origin) <= 0.001)))
            return null;

        return new(section, frame.Start, frame.End, frame.Axis, frame.HeightAxis, frame.WidthAxis);
    }

    internal static ModelCatalogOutlineMemberGeometry? ReadParametricProfile(ModelPart part)
    {
        if (part is not { ParametricProfile: { } profile, ParametricProfilePlacement: { } placement,
                LocalFrame.Origin: var center } ||
            Read(part, 0, 0, placement.HeightOffset, placement.WidthOffset) is not { } frame ||
            !(Distance(frame.Start, center) <= 0.001))
            return null;

        // Positive section Y follows the saved K10 height direction, as for catalogue outlines.
        var sectionY = new ModelVector3D(-frame.HeightAxis.X, -frame.HeightAxis.Y, -frame.HeightAxis.Z);
        return new(profile.Outline, frame.Start, frame.End, frame.Axis, frame.WidthAxis, sectionY);
    }

    internal static ModelRectangularHollowMemberGeometry? ReadRectangularHollow(ModelPart part, ProfileCatalogDocument? catalog)
    {
        if (part.ISectionPlacement is not { HeightFactor: 0, WidthFactor: 0 } ||
            catalog is null || !catalog.TryGetRectangularHollowSection(part.Profile, out var section) ||
            ReadReferenceFrame(part) is not { } frame)
            return null;

        return new(section, frame.Start, frame.End, frame.Axis, frame.HeightAxis, frame.WidthAxis);
    }

    internal static ModelTaperedSectionGeometry? ReadTaperedI(ModelPart part)
    {
        if (part.TaperedISection is not { } section || ReadReferenceFrame(part) is not { } frame)
            return null;

        double length = Distance(frame.Start, frame.End);
        double slope = (section.EndHeight - section.StartHeight) / length;
        double upperDepth = section.FlangeThickness * double.Hypot(1, slope);
        if (!(Math.Min(section.StartHeight, section.EndHeight) > section.FlangeThickness + upperDepth))
            return null;

        return new(frame.Start, frame.End, frame.Axis,
            Array.AsReadOnly(Contour(frame.Start, section.StartHeight)), Array.AsReadOnly(Contour(frame.End, section.EndHeight)));

        ModelVector3D[] Contour(ModelVector3D origin, double height)
        {
            double flange = section.FlangeWidth / 2, web = section.WebThickness / 2;
            double lower = section.FlangeThickness, upper = height - upperDepth;
            return
            [
                At(0, -flange), At(lower, -flange), At(lower, -web), At(upper, -web), At(upper, -flange),
                At(height, -flange), At(height, flange), At(upper, flange), At(upper, web), At(lower, web),
                At(lower, flange), At(0, flange),
            ];

            ModelVector3D At(double y, double z) => frame.At(origin, z, -(y + section.LowerFlangeOffset));
        }
    }

    internal static ModelTaperedSectionGeometry? ReadTaperedRectangularCut(ModelPart part)
    {
        const double originTolerance = 0.00001;
        if (part is not { Type: 11, Subtype: 0, HasDefaultPositioning: true, TaperedRectangularSection: { } section,
                LocalFrame: { } local, StartPoint: { } start, EndPoint: { } end } ||
            Read(start, end, local.Axes, 0, 0, 0, 0) is not { } frame ||
            !IsUsable(section.Start) || !IsUsable(section.End) ||
            !(Distance(frame.Start, new(local.Origin.X, local.Origin.Y, local.Origin.Z)) <= originTolerance))
            return null;

        return new(frame.Start, frame.End, frame.Axis,
            Array.AsReadOnly(Contour(frame.Start, section.Start)), Array.AsReadOnly(Contour(frame.End, section.End)));

        ModelVector3D[] Contour(ModelVector3D center, ModelRectangularSection size)
        {
            double w = size.Width / 2, h = size.Height / 2;
            return [frame.At(center, -w, -h), frame.At(center, w, -h),
                frame.At(center, w, h), frame.At(center, -w, h)];
        }

        static bool IsUsable(ModelRectangularSection size) =>
            size.Height > 0 && size.Width > 0 && double.IsFinite(size.Height) && double.IsFinite(size.Width);
    }

    private static double Distance(ModelVector3D a, ModelVector3D b) =>
        double.Hypot(double.Hypot(a.X - b.X, a.Y - b.Y), a.Z - b.Z);

    internal static IReadOnlyDictionary<int, ModelRoundExtension> ReadRoundExtensions(IReadOnlyList<ModelPart> parts)
    {
        var result = new Dictionary<int, ModelRoundExtension>();
        foreach (var (part, operand) in ReadUniqueRoundExtensionPairs(parts))
            if (ReadRoundExtension(part, operand) is { } extension)
                result.Add(part.Id, extension);
        return result.AsReadOnly();
    }

    internal static IReadOnlyDictionary<int, ModelRoundPolybeamExtension> ReadRoundPolybeamExtensions(IReadOnlyList<ModelPart> parts)
    {
        var result = new Dictionary<int, ModelRoundPolybeamExtension>();
        foreach (var (part, operand) in ReadUniqueRoundExtensionPairs(parts))
            if (ReadRoundPolybeamExtension(part, operand) is { } extension)
                result.Add(part.Id, extension);
        return result.AsReadOnly();
    }

    private static IEnumerable<(ModelPart Host, ModelPart Operand)> ReadUniqueRoundExtensionPairs(IReadOnlyList<ModelPart> parts)
    {
        var owners = parts.SelectMany(part => part.GeometryOperations)
            .Where(operation => operation.Relation.Type == 38).ToLookup(operation => operation.Operand.Id);
        foreach (var part in parts)
            if (part.GeometryOperations is [var operation] && operation.Relation.Type == 38 &&
                owners[operation.Operand.Id].Count() == 1)
                yield return (part, operation.Operand);
    }

    private static ModelRoundExtension? ReadRoundExtension(ModelPart part, ModelPart operand)
    {
        if (part is not { IsCuttingOperand: false, PlaneOperations.Count: 0, RoundSection: { InnerDiameter: 0 } section,
                ISectionPlacement: { HeightFactor: 0, WidthFactor: 0 } } ||
            ReadRoundExtensionOperand(operand, section.OuterDiameter) is not { } tip ||
            Read(part, 0, 0, 0, 0) is not { } body)
            return null;

        var added = tip.Frame;
        var delta = Difference(added.End, body.End);
        double length = delta.Dot(body.Axis);
        var axialEnd = new ModelVector3D(body.End.X + body.Axis.X * length,
            body.End.Y + body.Axis.Y * length, body.End.Z + body.Axis.Z * length);
        if (!(length > 0 && CloseRoundJoint(added.Start, body.End) && CloseRoundJoint(added.End, axialEnd)))
            return null;

        return new(operand.Id, body.Start, body.End, axialEnd, body.Axis, body.WidthAxis, body.HeightAxis,
            section.OuterDiameter / 2, tip.Radius);
    }

    private static ModelRoundPolybeamExtension? ReadRoundPolybeamExtension(ModelPart part, ModelPart operand)
    {
        if (part.IsCuttingOperand || part.PlaneOperations.Count != 0 ||
            part.ResolveRoundPolybeamGeometry() is not { Section.InnerDiameter: 0, LegStart: { } shoulder } sweep ||
            ReadRoundExtensionOperand(operand, sweep.Section.OuterDiameter) is not { } tip ||
            !CloseRoundJoint(tip.Frame.End, shoulder) ||
            Difference(sweep.ArcStart, shoulder).Unit() is not { } incoming)
            return null;

        double length = Difference(shoulder, tip.Frame.Start).Dot(incoming);
        var axialStart = new ModelVector3D(shoulder.X - incoming.X * length,
            shoulder.Y - incoming.Y * length, shoulder.Z - incoming.Z * length);
        return length > 0 && CloseRoundJoint(tip.Frame.Start, axialStart)
            ? new(operand.Id, axialStart, tip.Radius) : null;
    }

    private static (PlacedFrame Frame, double Radius)? ReadRoundExtensionOperand(ModelPart operand, double bodyDiameter)
    {
        if (operand is not { Type: 38, Subtype: 0, IsCuttingOperand: false, PlaneOperations.Count: 0,
                GeometryOperations.Count: 0, StartPoint: { } start, EndPoint: { } end, LocalFrame: { } local,
                RoundSection: { InnerDiameter: 0 } tip, ISectionPlacement: { HeightFactor: 0, WidthFactor: 0 } } ||
            !(tip.OuterDiameter > 0 && bodyDiameter > tip.OuterDiameter && double.IsFinite(bodyDiameter)) ||
            Read(start, end, local.Axes, 0, 0, 0, 0) is not { } placed)
            return null;
        return CloseRoundJoint(placed.Start, local.Origin) ? (placed, tip.OuterDiameter / 2) : null;
    }

    private static bool CloseRoundJoint(ModelVector3D a, ModelVector3D b)
    {
        const double tolerance = 1e-6;
        var delta = Difference(a, b);
        return delta.Dot(delta) <= tolerance * tolerance;
    }

    private static ModelVector3D Difference(ModelVector3D a, ModelVector3D b) =>
        new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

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
        ModelVector3D Start, ModelVector3D End, ModelVector3D Axis, ModelVector3D HeightAxis, ModelVector3D WidthAxis)
    {
        internal ModelVector3D At(ModelVector3D origin, double width, double height) => new(
            origin.X + WidthAxis.X * width + HeightAxis.X * height,
            origin.Y + WidthAxis.Y * width + HeightAxis.Y * height,
            origin.Z + WidthAxis.Z * width + HeightAxis.Z * height);
    }
}
