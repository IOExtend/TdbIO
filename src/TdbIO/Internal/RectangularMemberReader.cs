namespace TdbIO.Internal;

internal static class RectangularMemberReader
{
    internal static ModelRectangularMemberGeometry? Read(ModelPart part)
    {
        if (part is not
            {
                Type: 2, Subtype: 0, StartPoint: { } start, EndPoint: { } end, LocalFrame.Axes: { } axes,
                RectangularSection: { } section, RectangularSectionPlacement: { } placement
            })
            return null;

        var direction = new ModelVector3D(end.X - start.X, end.Y - start.Y, end.Z - start.Z);
        if (direction.Unit() is not { } along || axes.FirstDirection.Unit() is not { } savedAlong ||
            axes.SecondDirection.Unit() is not { } savedHeight)
            return null;

        const double directionTolerance = 1e-8;
        const double minimumLength = 0.001;
        double length = direction.Dot(along);
        if (!(length >= minimumLength) || !(length + placement.EndOffset - placement.StartOffset >= minimumLength) ||
            !(along.Dot(savedAlong) >= 1 - directionTolerance) || !(Math.Abs(along.Dot(savedHeight)) <= directionTolerance) ||
            along.Cross(savedHeight).Unit() is not { } widthAxis)
            return null;

        var heightAxis = along.Cross(widthAxis);
        return new(section, Place(start, placement.StartOffset), Place(end, placement.EndOffset), along, heightAxis, widthAxis);

        ModelVector3D Place(ModelPoint point, double alongOffset) => new(
            point.X + widthAxis.X * placement.WidthOffset - heightAxis.X * placement.HeightOffset + along.X * alongOffset,
            point.Y + widthAxis.Y * placement.WidthOffset - heightAxis.Y * placement.HeightOffset + along.Y * alongOffset,
            point.Z + widthAxis.Z * placement.WidthOffset - heightAxis.Z * placement.HeightOffset + along.Z * alongOffset);
    }
}
