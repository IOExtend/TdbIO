using IOScene;

namespace TdbIO.Scene;

internal static class RectangularSectionMesh
{
    internal static SceneGeometry? Create(int id, ModelPart part, ModelPoint start, ModelPoint end)
    {
        if (part is not { RectangularSection: { } section, RectangularSectionPlacement: { } placement } ||
            SectionExtrusionFrame.Create(part, start, end)?.WithOffsets(
                placement.StartOffset, placement.EndOffset, placement.HeightOffset, placement.WidthOffset) is not { } frame)
            return null;

        double h = section.Height / 2;
        double w = section.Width / 2;
        Vector2d[] contour = [new(-w, -h), new(w, -h), new(w, h), new(-w, h)];
        Vector3d[] front = contour.Select(point => frame.At(frame.End, point)).ToArray();
        Vector3d[] back = contour.Select(point => frame.At(frame.Start, point)).ToArray();
        return ExtrusionMesh.Create(id, front, back, frame.Axis);
    }
}
