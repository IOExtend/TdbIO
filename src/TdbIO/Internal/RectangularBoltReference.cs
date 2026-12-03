namespace TdbIO.Internal;

internal sealed record RectangularBoltReference(
    ModelVector3D Origin, ModelVector3D FirstPoint, ModelVector3D SecondPoint, RectangularBoltReference.FacePair[] Faces)
{
    internal static RectangularBoltReference? Read(ModelBoltPenetration passage)
    {
        if (passage.FirstLocalPoint is not { } first || passage.SecondLocalPoint is not { } second ||
            passage.First.Part is not
            {
                Type: 2, Subtype: 0, IsCuttingOperand: false, StartPoint: { } start, EndPoint: { } end,
                RectangularSection: { } section, RectangularSectionPlacement: { } placement, LocalFrame.Axes: { } axes
            })
            return null;

        var origin = new ModelVector3D(start.X, start.Y, start.Z);
        var direction = RelativeTo(new(end.X, end.Y, end.Z), origin);
        if (direction.Unit() is not { } along || axes.FirstDirection.Unit() is not { } savedAlong ||
            axes.SecondDirection.Unit() is not { } savedHeight)
            return null;

        const double directionTolerance = 1e-8;
        double length = direction.Dot(along);
        if (!(length >= 0.001) || !(length + placement.EndOffset - placement.StartOffset >= 0.001) ||
            !(along.Dot(savedAlong) >= 1 - directionTolerance) || !(Math.Abs(along.Dot(savedHeight)) <= directionTolerance) ||
            along.Cross(savedHeight).Unit() is not { } widthAxis)
            return null;

        var heightAxis = along.Cross(widthAxis);
        double halfHeight = section.Height / 2, halfWidth = section.Width / 2;
        return new(origin, first, second,
        [
            new(along, placement.StartOffset, length + placement.EndOffset),
            new(heightAxis, -placement.HeightOffset - halfHeight, -placement.HeightOffset + halfHeight),
            new(widthAxis, placement.WidthOffset - halfWidth, placement.WidthOffset + halfWidth)
        ]);
    }

    internal bool Matches(ModelBoltFrame frame, double faceTolerance, double axisTolerance)
    {
        var first = RelativeTo(frame.ToModelPoint(FirstPoint), Origin);
        var second = RelativeTo(frame.ToModelPoint(SecondPoint), Origin);
        bool opposing = false;
        foreach (var face in Faces)
        {
            double a = first.Dot(face.Normal), b = second.Dot(face.Normal);
            double low = Math.Min(a, b), high = Math.Max(a, b);
            if (!(low >= face.Minimum - faceTolerance && high <= face.Maximum + faceTolerance))
                return false;

            if (Math.Abs(Math.Abs(frame.AxisZ.Dot(face.Normal)) - 1) <= axisTolerance &&
                Math.Abs(low - face.Minimum) <= faceTolerance && Math.Abs(high - face.Maximum) <= faceTolerance)
                opposing = true;
        }
        return opposing;
    }

    private static ModelVector3D RelativeTo(ModelVector3D point, ModelVector3D origin) =>
        new(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z);

    internal readonly record struct FacePair(ModelVector3D Normal, double Minimum, double Maximum);
}
