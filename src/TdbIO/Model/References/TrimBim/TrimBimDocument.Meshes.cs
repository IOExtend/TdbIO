using TdbIO.Internal;
using static TdbIO.Internal.TrimBimContainerReader;

namespace TdbIO;

public sealed partial class TrimBimDocument
{
    private const int GeometryTransformSize = 48;
    private const int GeometryAppearanceSize = 20;
    private const int GeometryDescriptorSize = 32;
    private const int GeometryInstanceSize = 20;
    private const int GeometryLayerVectorIndex = 2;
    private const uint TexturedMeshType = 6;
    private const uint MeshWithNormalsType = 7;
    private static readonly GeometryLayout[] PolygonLayouts =
    [
        new(6, 1, "polygon mesh", 12),
        new(12, TexturedMeshType, "textured mesh", 20),
        new(13, MeshWithNormalsType, "mesh with normals", 24),
    ];

    private readonly record struct GeometryLayout(int VectorIndex, uint Type, string Name, int VertexSize = 0);
    private readonly record struct GeometryGroup(GeometryLayout Layout, long Offset, uint Count, int FirstIndex);

    /// <summary>Reads the saved geometry layer names in vector order.</summary>
    /// <exception cref="InvalidDataException">The layer name vector or a stored string is invalid.</exception>
    public IReadOnlyList<string> ReadGeometryLayerNames()
    {
        var (vectors, count) = ReadGeometryVectors();
        return count <= GeometryLayerVectorIndex ? [] : ReadStrings(vectors, GeometryLayerVectorIndex);
    }

    /// <summary>Enumerates the stored polygon meshes. Mesh vertices and contour indices are read on enumeration.</summary>
    /// <exception cref="InvalidDataException">The mesh tables, vertices or polygon indices are invalid.</exception>
    public IEnumerable<TrimBimPolygonMesh> ReadPolygonMeshes()
    {
        var (vectors, vectorCount) = ReadGeometryVectors();
        foreach (var group in ReadGeometryGroups(vectors, vectorCount, PolygonLayouts))
        {
            int stride = group.Layout.VertexSize;
            for (int i = 0; i < group.Count; i++)
            {
                long mesh = FollowOffset(Payload.Span, group.Offset + sizeof(uint) * (long)i);
                long vertexField = ReadTableField(Payload.Span, mesh, 2)
                    ?? throw FormatError.At("Missing TrimBIM mesh vertices", mesh);
                long vertexVector = FollowOffset(Payload.Span, vertexField);
                int vertexCount = (int)ReadVectorCount(Payload.Span, vertexVector, stride);
                long vertices = vertexVector + sizeof(uint);
                yield return new TrimBimPolygonMesh(group.FirstIndex + i, vertexCount,
                    ReadMeshVectors(vertices, vertexCount, stride), ReadPolygons(mesh, vertexCount))
                {
                    TextureCoordinates = group.Layout.Type == TexturedMeshType
                        ? ReadTextureCoordinates(vertices + 12, vertexCount, stride) : null,
                    Normals = group.Layout.Type == MeshWithNormalsType
                        ? ReadMeshVectors(vertices + 12, vertexCount, stride) : null,
                };
            }
        }
    }

    /// <summary>Enumerates polygon mesh instances in their stored order.</summary>
    /// <exception cref="InvalidDataException">A geometry instance or a referenced table entry is invalid.</exception>
    public IEnumerable<TrimBimPolygonMeshInstance> ReadPolygonMeshInstances()
    {
        foreach (var instance in ReadGeometryInstances(PolygonLayouts))
        {
            yield return new TrimBimPolygonMeshInstance(instance.ObjectIndex, instance.GeometryIndex,
                instance.Origin, instance.AxisX, instance.AxisY)
            {
                Color = instance.Color,
                TextureIndex = instance.TextureIndex,
                LayerName = instance.LayerName,
            };
        }
    }

    private IEnumerable<(int ObjectIndex, int GeometryIndex, ModelVector3D Origin, ModelVector3D AxisX,
        ModelVector3D AxisY, TrimBimColor? Color, int? TextureIndex, string? LayerName)> ReadGeometryInstances(GeometryLayout[] layouts)
    {
        var (geometryVectors, geometryVectorCount) = ReadGeometryVectors();
        var groups = ReadGeometryGroups(geometryVectors, geometryVectorCount, layouts).ToDictionary(g => g.Layout.Type);
        if (groups.Count == 0) yield break;
        var (instances, instanceCount) = ReadOffsetVector(geometryVectors, index: 4, GeometryInstanceSize);
        if (instanceCount == 0) yield break;

        var (_, placementCount) = ReadObjectVector(index: 0, PlacementSize);
        var (transforms, transformCount) = ReadOffsetVector(geometryVectors, index: 0, GeometryTransformSize);
        var (appearances, appearanceCount) = ReadOffsetVector(geometryVectors, index: 1, GeometryAppearanceSize);
        var (descriptors, descriptorCount) = ReadOffsetVector(geometryVectors, index: 3, GeometryDescriptorSize);
        var layers = ReadStrings(geometryVectors, GeometryLayerVectorIndex);
        uint textureCount = groups.ContainsKey(TexturedMeshType)
            ? ReadOffsetVector(geometryVectors, TextureVectorIndex, sizeof(uint)).Count : 0;
        for (int i = 0; i < instanceCount; i++)
        {
            long instance = instances + (long)i * GeometryInstanceSize;
            uint descriptorIndex = ReadBoundedIndex(instance + 8, descriptorCount, "geometry descriptor");
            long descriptor = descriptors + (long)descriptorIndex * GeometryDescriptorSize;
            if (!groups.TryGetValue(Bytes.U32(Payload.Span, descriptor), out var group)) continue;

            uint geometryIndex = ReadBoundedIndex(descriptor + 4, group.Count, group.Layout.Name);
            uint objectIndex = ReadBoundedIndex(instance + 4, placementCount, "object placement");
            uint transformIndex = ReadBoundedIndex(instance, transformCount, "geometry transform");
            long transform = transforms + (long)transformIndex * GeometryTransformSize;
            var (color, textureIndex) = ReadInstanceAppearance(instance + 12, appearances, appearanceCount,
                group.Layout.Type == TexturedMeshType, textureCount);
            string? layer = layers.Length == 0 ? null
                : layers[ReadBoundedIndex(instance + 16, (uint)layers.Length, "geometry layer")];
            yield return ((int)objectIndex, group.FirstIndex + (int)geometryIndex,
                ReadDoubleVector(Payload.Span, transform), ReadFloatVector(Payload.Span, transform + 24),
                ReadFloatVector(Payload.Span, transform + 36), color, textureIndex, layer);
        }
    }

    private IEnumerable<GeometryGroup> ReadGeometryGroups(long vectors, uint vectorCount, GeometryLayout[] layouts)
    {
        int first = 0;
        foreach (var layout in layouts)
        {
            if (vectorCount <= layout.VectorIndex) continue;
            var (offset, count) = ReadOffsetVector(vectors, layout.VectorIndex, sizeof(uint));
            yield return new GeometryGroup(layout, offset, count, first);
            first += (int)count;
        }
    }

    private (TrimBimColor? Color, int? TextureIndex) ReadInstanceAppearance(long indexOffset, long appearances,
        uint count, bool includeTexture, uint textureCount)
    {
        if (count == 0) return default;
        uint index = ReadBoundedIndex(indexOffset, count, "geometry appearance");
        long offset = appearances + (long)index * GeometryAppearanceSize;
        uint rgba = Bytes.U32(Payload.Span, offset);
        var color = new TrimBimColor((byte)rgba, (byte)(rgba >> 8), (byte)(rgba >> 16), (byte)(rgba >> 24));
        int textureIndex = includeTexture ? Bytes.I32(Payload.Span, offset + 4) : -1;
        if (textureIndex < -1 || (textureIndex >= 0 && (uint)textureIndex >= textureCount))
            throw FormatError.At("Invalid TrimBIM texture index", offset + 4);
        return (color, textureIndex < 0 ? null : textureIndex);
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

    private IEnumerable<ModelVector3D> ReadMeshVectors(long offset, int count, int stride)
    {
        for (int i = 0; i < count; i++)
            yield return ReadFloatVector(Payload.Span, offset + (long)stride * i);
    }

    private IEnumerable<TrimBimTextureCoordinate> ReadTextureCoordinates(long offset, int count, int stride)
    {
        for (int i = 0; i < count; i++)
        {
            long row = offset + (long)stride * i;
            float u = Bytes.F32(Payload.Span, row), v = Bytes.F32(Payload.Span, row + 4);
            if (!float.IsFinite(u) || !float.IsFinite(v))
                throw FormatError.At("Non-finite TrimBIM texture coordinate", row);
            yield return new TrimBimTextureCoordinate(u, v);
        }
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
