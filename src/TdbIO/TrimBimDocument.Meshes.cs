using TdbIO.Internal;

namespace TdbIO;

public sealed partial class TrimBimDocument
{
    /// <summary>Enumerates the stored polygon meshes. Mesh vertices and contour indices are read on enumeration.</summary>
    /// <exception cref="InvalidDataException">The mesh tables, vertices or polygon indices are invalid.</exception>
    public IEnumerable<TrimBimPolygonMesh> ReadPolygonMeshes()
    {
        long root = FollowOffset(Payload.Span, 0);
        if (ReadTableField(Payload.Span, root, 2) is not long geometryField) yield break;
        long geometryVectors = FollowOffset(Payload.Span, geometryField);
        const int polygonMeshVectorIndex = 6;
        uint geometryVectorCount = ReadVectorCount(Payload.Span, geometryVectors, sizeof(uint));
        if (geometryVectorCount <= polygonMeshVectorIndex) yield break;

        long meshes = FollowOffset(Payload.Span, geometryVectors + sizeof(uint) * (1 + polygonMeshVectorIndex));
        uint meshCount = ReadVectorCount(Payload.Span, meshes, sizeof(uint));
        for (int i = 0; i < meshCount; i++)
        {
            long mesh = FollowOffset(Payload.Span, meshes + sizeof(uint) * (1L + i));
            long vertexField = ReadTableField(Payload.Span, mesh, 2)
                ?? throw FormatError.At("Missing TrimBIM mesh vertices", mesh);
            long vertices = FollowOffset(Payload.Span, vertexField);
            int vertexCount = (int)ReadVectorCount(Payload.Span, vertices, sizeof(float) * 3);
            yield return new TrimBimPolygonMesh(i, vertexCount,
                ReadMeshVertices(vertices + sizeof(uint), vertexCount), ReadPolygons(mesh, vertexCount));
        }
    }

    private IEnumerable<ModelVector3D> ReadMeshVertices(long offset, int count)
    {
        for (int i = 0; i < count; i++)
            yield return ReadFloatVector(Payload.Span, offset + sizeof(float) * 3L * i);
    }

    private IEnumerable<TrimBimPolygon> ReadPolygons(long mesh, int meshVertexCount)
    {
        for (int list = 0; list < 2; list++)
        {
            if (ReadTableField(Payload.Span, mesh, list) is not long polygonField) continue;
            long polygons = FollowOffset(Payload.Span, polygonField);
            uint count = ReadVectorCount(Payload.Span, polygons, sizeof(uint));
            for (int i = 0; i < count; i++)
            {
                long polygon = FollowOffset(Payload.Span, polygons + sizeof(uint) * (1L + i));
                long indexField = ReadTableField(Payload.Span, polygon, list)
                    ?? throw FormatError.At("Missing TrimBIM polygon vertex indices", polygon);
                long indices = FollowOffset(Payload.Span, indexField);
                int contourCount = (int)ReadVectorCount(Payload.Span, indices, sizeof(ushort));
                yield return new TrimBimPolygon(contourCount, ReadVertexIndices(indices + sizeof(uint), contourCount, meshVertexCount));
            }
        }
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
