using TdbIO.Internal;

namespace TdbIO;

public sealed partial class TrimBimDocument
{
    private const int PolygonMeshVectorIndex = 6;
    private const int GeometryTransformSize = 48;
    private const int GeometryAppearanceSize = 20;
    private const int GeometryDescriptorSize = 32;
    private const int GeometryInstanceSize = 20;
    private const uint PolygonMeshGeometryType = 1;

    /// <summary>Enumerates the stored polygon meshes. Mesh vertices and contour indices are read on enumeration.</summary>
    /// <exception cref="InvalidDataException">The mesh tables, vertices or polygon indices are invalid.</exception>
    public IEnumerable<TrimBimPolygonMesh> ReadPolygonMeshes()
    {
        var (geometryVectors, geometryVectorCount) = ReadGeometryVectors();
        if (geometryVectorCount <= PolygonMeshVectorIndex) yield break;
        var (meshes, meshCount) = ReadOffsetVector(geometryVectors, PolygonMeshVectorIndex, sizeof(uint));
        for (int i = 0; i < meshCount; i++)
        {
            long mesh = FollowOffset(Payload.Span, meshes + sizeof(uint) * (long)i);
            long vertexField = ReadTableField(Payload.Span, mesh, 2)
                ?? throw FormatError.At("Missing TrimBIM mesh vertices", mesh);
            long vertices = FollowOffset(Payload.Span, vertexField);
            int vertexCount = (int)ReadVectorCount(Payload.Span, vertices, sizeof(float) * 3);
            yield return new TrimBimPolygonMesh(i, vertexCount,
                ReadMeshVertices(vertices + sizeof(uint), vertexCount), ReadPolygons(mesh, vertexCount));
        }
    }

    /// <summary>Enumerates polygon mesh instances in their stored order.</summary>
    /// <exception cref="InvalidDataException">A geometry instance or a referenced table entry is invalid.</exception>
    public IEnumerable<TrimBimPolygonMeshInstance> ReadPolygonMeshInstances()
    {
        foreach (var instance in ReadGeometryInstances(PolygonMeshVectorIndex, PolygonMeshGeometryType, "polygon mesh"))
        {
            yield return new TrimBimPolygonMeshInstance(instance.ObjectIndex, instance.GeometryIndex,
                instance.Origin, instance.AxisX, instance.AxisY) { Color = instance.Color };
        }
    }

    private IEnumerable<(int ObjectIndex, int GeometryIndex, ModelVector3D Origin, ModelVector3D AxisX,
        ModelVector3D AxisY, TrimBimColor? Color)> ReadGeometryInstances(int vectorIndex, uint geometryType, string geometryName)
    {
        var (geometryVectors, geometryVectorCount) = ReadGeometryVectors();
        if (geometryVectorCount <= vectorIndex) yield break;
        var (_, geometryCount) = ReadOffsetVector(geometryVectors, vectorIndex, sizeof(uint));
        var (instances, instanceCount) = ReadOffsetVector(geometryVectors, index: 4, GeometryInstanceSize);
        if (instanceCount == 0) yield break;

        var (_, placementCount) = ReadObjectVector(index: 0, PlacementSize);
        var (transforms, transformCount) = ReadOffsetVector(geometryVectors, index: 0, GeometryTransformSize);
        var (appearances, appearanceCount) = ReadOffsetVector(geometryVectors, index: 1, GeometryAppearanceSize);
        var (descriptors, descriptorCount) = ReadOffsetVector(geometryVectors, index: 3, GeometryDescriptorSize);
        for (int i = 0; i < instanceCount; i++)
        {
            long instance = instances + (long)i * GeometryInstanceSize;
            uint descriptorIndex = ReadBoundedIndex(instance + 8, descriptorCount, "geometry descriptor");
            long descriptor = descriptors + (long)descriptorIndex * GeometryDescriptorSize;
            if (Bytes.U32(Payload.Span, descriptor) != geometryType) continue;

            uint geometryIndex = ReadBoundedIndex(descriptor + 4, geometryCount, geometryName);
            uint objectIndex = ReadBoundedIndex(instance + 4, placementCount, "object placement");
            uint transformIndex = ReadBoundedIndex(instance, transformCount, "geometry transform");
            long transform = transforms + (long)transformIndex * GeometryTransformSize;
            yield return ((int)objectIndex, (int)geometryIndex,
                ReadDoubleVector(Payload.Span, transform), ReadFloatVector(Payload.Span, transform + 24),
                ReadFloatVector(Payload.Span, transform + 36), ReadInstanceColor(instance + 12, appearances, appearanceCount));
        }
    }

    private TrimBimColor? ReadInstanceColor(long indexOffset, long appearances, uint count)
    {
        if (count == 0) return null;
        uint index = ReadBoundedIndex(indexOffset, count, "geometry appearance");
        uint rgba = Bytes.U32(Payload.Span, appearances + (long)index * GeometryAppearanceSize);
        return new TrimBimColor((byte)rgba, (byte)(rgba >> 8), (byte)(rgba >> 16), (byte)(rgba >> 24));
    }

    private (long Offset, uint Count) ReadGeometryVectors()
    {
        var bytes = Payload.Span;
        long root = FollowOffset(bytes, 0);
        if (ReadTableField(bytes, root, 2) is not long geometryField) return default;
        long vectors = FollowOffset(bytes, geometryField);
        return (vectors, ReadVectorCount(bytes, vectors, sizeof(uint)));
    }

    private uint ReadBoundedIndex(long offset, uint count, string vector)
    {
        uint index = Bytes.U32(Payload.Span, offset);
        if (index >= count)
            throw FormatError.At($"TrimBIM {vector} index is outside the vector", offset);
        return index;
    }

    private IEnumerable<ModelVector3D> ReadMeshVertices(long offset, int count)
    {
        for (int i = 0; i < count; i++)
            yield return ReadFloatVector(Payload.Span, offset + sizeof(float) * 3L * i);
    }

    private IEnumerable<TrimBimPolygon> ReadPolygons(long mesh, int meshVertexCount)
    {
        uint outerCount = 0;
        for (int list = 0; list < 2; list++)
        {
            if (ReadTableField(Payload.Span, mesh, list) is not long polygonField) continue;
            long polygons = FollowOffset(Payload.Span, polygonField);
            uint count = ReadVectorCount(Payload.Span, polygons, sizeof(uint));
            if (list == 0) outerCount = count;
            for (int i = 0; i < count; i++)
            {
                long polygon = FollowOffset(Payload.Span, polygons + sizeof(uint) * (1L + i));
                long indexField = ReadTableField(Payload.Span, polygon, list)
                    ?? throw FormatError.At("Missing TrimBIM polygon vertex indices", polygon);
                long indices = FollowOffset(Payload.Span, indexField);
                int contourCount = (int)ReadVectorCount(Payload.Span, indices, sizeof(ushort));
                yield return new TrimBimPolygon(contourCount, ReadVertexIndices(indices + sizeof(uint), contourCount, meshVertexCount))
                {
                    OuterContourIndex = list == 0 ? null : ReadOuterContourIndex(polygon, outerCount),
                };
            }
        }
    }

    private int ReadOuterContourIndex(long polygon, uint outerCount)
    {
        long? field = ReadTableField(Payload.Span, polygon, 0, sizeof(ushort));
        ushort index = field is long offset ? Bytes.U16(Payload.Span, offset) : (ushort)0;
        if (index >= outerCount)
            throw FormatError.At("TrimBIM hole references a missing outer contour", field ?? polygon);
        return index;
    }

    private IEnumerable<ushort> ReadVertexIndices(long offset, int count, int meshVertexCount)
    {
        for (int i = 0; i < count; i++)
        {
            long at = offset + sizeof(ushort) * (long)i;
            ushort index = Bytes.U16(Payload.Span, at);
            if (index >= meshVertexCount)
                throw FormatError.At("TrimBIM polygon vertex index is outside the mesh", at);
            yield return index;
        }
    }
}
