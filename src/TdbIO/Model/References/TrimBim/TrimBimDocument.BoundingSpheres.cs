using TdbIO.Internal;
using static TdbIO.Internal.TrimBimContainerReader;

namespace TdbIO;

/// <summary>A bounding sphere derived from the saved radial extents of a TrimBIM object.</summary>
/// <param name="ObjectIndex">The index of the object in the placement vector.</param>
/// <param name="Center">The stored center in cache coordinates.</param>
/// <param name="Radius">The largest of the eight stored radii, in cache units.</param>
public readonly record struct TrimBimObjectBoundingSphere(int ObjectIndex, ModelVector3D Center, double Radius);

public sealed partial class TrimBimDocument
{
    private const int BoundingSphereVectorIndex = 4;
    private const uint BoundingSpherePlacementKind = 2;
    private const int BoundingSphereRowSize = 11 * sizeof(double);
    private const int BoundingSphereCenterSize = 3 * sizeof(double);

    /// <summary>Enumerates saved bounding spheres for the supported DWG object placement layout, in placement order.</summary>
    /// <remarks>The radius describes the saved geometry and can differ slightly from distances computed from the cached mesh.</remarks>
    /// <exception cref="InvalidDataException">A referenced sphere vector or record is malformed.</exception>
    public IEnumerable<TrimBimObjectBoundingSphere> ReadObjectBoundingSpheres()
    {
        if (ReadVectorCount(Payload.Span, _objectVectorsOffset, sizeof(uint)) <= BoundingSphereVectorIndex)
            yield break;

        var (placements, placementCount) = ReadObjectVector(index: 0, PlacementSize);
        (long Offset, uint Count)? spheres = null;
        for (int index = 0; index < placementCount; index++)
        {
            var bytes = Payload.Span;
            long placement = placements + (long)index * PlacementSize;
            if (Bytes.U32(bytes, placement) != BoundingSpherePlacementKind) continue;

            var (offset, count) = spheres ??= ReadObjectVector(BoundingSphereVectorIndex, BoundingSphereRowSize);
            long indexOffset = placement + sizeof(uint);
            uint sphereIndex = Bytes.U32(bytes, indexOffset);
            if (sphereIndex >= count)
                throw FormatError.At("TrimBIM bounding sphere index is outside the vector", indexOffset);

            long record = offset + (long)sphereIndex * BoundingSphereRowSize;
            var center = ReadDoubleVector(bytes, record);
            double radius = 0;
            for (int field = BoundingSphereCenterSize; field < BoundingSphereRowSize; field += sizeof(double))
            {
                double value = Bytes.F64(bytes, record + field);
                if (!double.IsFinite(value) || value < 0)
                    throw FormatError.At("Invalid TrimBIM bounding sphere radius", record + field);
                radius = Math.Max(radius, value);
            }
            yield return new TrimBimObjectBoundingSphere(index, center, radius);
        }
    }
}
