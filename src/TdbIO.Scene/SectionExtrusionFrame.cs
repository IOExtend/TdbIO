using IOScene;

namespace TdbIO.Scene;

internal readonly record struct SectionExtrusionFrame(
    Vector3d Start, Vector3d End, Vector3d Axis, Vector3d WidthAxis, Vector3d HeightAxis)
{
    internal const double MetresPerMillimetre = 0.001;

    internal Vector3d At(Vector3d origin, Vector2d point) =>
        origin + WidthAxis * (point.X * MetresPerMillimetre) + HeightAxis * (point.Y * MetresPerMillimetre);
}
