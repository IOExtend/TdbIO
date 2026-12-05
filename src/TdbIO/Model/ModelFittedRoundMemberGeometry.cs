namespace TdbIO;

/// <summary>A straight circular member with at least one effective end fitting.</summary>
/// <param name="Stock">The placed section before fittings, including its inner and outer diameters.</param>
/// <param name="Start">The resulting start face.</param>
/// <param name="End">The resulting end face.</param>
public readonly record struct ModelFittedRoundMemberGeometry(ModelRoundMemberGeometry Stock,
    ModelRoundEndGeometry Start, ModelRoundEndGeometry End);

/// <summary>A planar end of a solid or hollow circular member in model millimetres.</summary>
/// <param name="Center">Where the member axis meets the end plane.</param>
/// <param name="WidthDirection">The end-plane displacement per millimetre along the stock width axis.</param>
/// <param name="HeightDirection">The end-plane displacement per millimetre along the stock height axis.</param>
/// <param name="Normal">The outward unit normal.</param>
/// <remarks>On an oblique end, the directions include the axial shift and can be longer than one.</remarks>
public readonly record struct ModelRoundEndGeometry(ModelVector3D Center, ModelVector3D WidthDirection,
    ModelVector3D HeightDirection, ModelVector3D Normal)
{
    /// <summary>Maps transverse stock coordinates in millimetres to a point on this end face.</summary>
    public ModelVector3D ToModelPoint(double width, double height) => new(
        Center.X + WidthDirection.X * width + HeightDirection.X * height,
        Center.Y + WidthDirection.Y * width + HeightDirection.Y * height,
        Center.Z + WidthDirection.Z * width + HeightDirection.Z * height);
}
