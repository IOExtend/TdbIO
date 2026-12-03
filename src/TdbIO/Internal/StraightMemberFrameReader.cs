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

    private static PlacedFrame? Read(ModelPart part, double startOffset, double endOffset, double heightOffset, double widthOffset)
    {
        if (part is not { Type: 2, Subtype: 0, StartPoint: { } start, EndPoint: { } end, LocalFrame.Axes: { } axes })
            return null;

        var direction = new ModelVector3D(end.X - start.X, end.Y - start.Y, end.Z - start.Z);
        if (direction.Unit() is not { } along || axes.FirstDirection.Unit() is not { } savedAlong ||
            axes.SecondDirection.Unit() is not { } savedHeight)
            return null;

        const double directionTolerance = 1e-8;
        const double minimumLength = 0.001;
        double length = direction.Dot(along);
        if (!(length >= minimumLength) || !(length + endOffset - startOffset >= minimumLength) ||
            !(along.Dot(savedAlong) >= 1 - directionTolerance) || !(Math.Abs(along.Dot(savedHeight)) <= directionTolerance) ||
            along.Cross(savedHeight).Unit() is not { } widthAxis)
            return null;

        var heightAxis = along.Cross(widthAxis);
        return new(Place(start, startOffset), Place(end, endOffset), along, heightAxis, widthAxis);

        ModelVector3D Place(ModelPoint point, double alongOffset) => new(
            point.X + widthAxis.X * widthOffset - heightAxis.X * heightOffset + along.X * alongOffset,
            point.Y + widthAxis.Y * widthOffset - heightAxis.Y * heightOffset + along.Y * alongOffset,
            point.Z + widthAxis.Z * widthOffset - heightAxis.Z * heightOffset + along.Z * alongOffset);
    }

    private readonly record struct PlacedFrame(
        ModelVector3D Start, ModelVector3D End, ModelVector3D Axis, ModelVector3D HeightAxis, ModelVector3D WidthAxis);
}
