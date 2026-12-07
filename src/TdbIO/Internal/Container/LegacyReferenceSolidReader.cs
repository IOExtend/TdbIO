namespace TdbIO.Internal;

internal static partial class LegacyReferenceCacheReader
{
    private const int SolidRecordHeaderSize = 3 * sizeof(uint);
    private const int SolidMeshHeaderSize = 2 * sizeof(uint);
    private const int SolidVertexSize = 3 * sizeof(double);
    private const int MinimumContourSize = 4 * sizeof(uint);

    public static LegacyReferenceSolidsDocument ReadSolids(byte[] data)
    {
        var solids = new List<LegacyReferenceSolid>();
        var ids = new HashSet<uint>();
        int unsupported = 0;
        foreach (var (id, body, size) in ReadRecords(data))
        {
            int end = body + size;
            Bytes.Need(body, SolidRecordHeaderSize, end, "Reference solid record header");
            if (!ids.Add(id)) throw FormatError.At("Duplicate reference solid ID", body - RecordHeaderSize);
            if (Bytes.U32(data, body + 8) != size - SolidRecordHeaderSize)
                throw FormatError.At("Invalid reference solid payload size", body + 8);
            uint kind = Bytes.U32(data, body + 4);
            if (kind is 2 or 3)
            {
                uint objectId = Bytes.U32(data, body);
                int offset = body + SolidRecordHeaderSize;
                Bytes.Need(offset, SolidMeshHeaderSize, end, "Reference solid mesh header");
                int vertexOffset = offset + SolidMeshHeaderSize;
                uint vertexCount = Bytes.U32(data, offset);
                uint faceCount = Bytes.U32(data, offset + sizeof(uint));
                long vertexBytes = (long)vertexCount * SolidVertexSize;
                Bytes.Need(vertexOffset, vertexBytes, end, "Reference solid vertices");
                int polygonOffset = vertexOffset + (int)vertexBytes;
                Bytes.Need(polygonOffset, (long)faceCount * (sizeof(uint) + MinimumContourSize), end, "Reference solid faces");
                var vertices = ReadVectors(data, vertexOffset, (int)vertexCount);
                var polygons = ReadSolidPolygons(data, polygonOffset, end, vertices.Length, faceCount);
                solids.Add(new LegacyReferenceSolid(id, objectId, kind, Array.AsReadOnly(vertices), polygons));
            }
            else
                unsupported++;
        }

        return new LegacyReferenceSolidsDocument(solids.AsReadOnly(), unsupported);
    }

    private static IReadOnlyList<LegacyReferencePolygon> ReadSolidPolygons(byte[] data, int offset, int end,
        int vertexCount, uint faceCount)
    {
        var polygons = new List<LegacyReferencePolygon>();
        var holes = new List<LegacyReferencePolygon>();
        for (int face = 0; face < faceCount; face++)
        {
            Bytes.Need(offset, sizeof(uint), end, "Reference solid hole count");
            uint holeCount = Bytes.U32(data, offset);
            offset += sizeof(uint);
            polygons.Add(ReadSolidContour(data, ref offset, end, vertexCount, null));
            Bytes.Need(offset, (long)holeCount * MinimumContourSize, end, "Reference solid holes");
            for (int hole = 0; hole < holeCount; hole++)
                holes.Add(ReadSolidContour(data, ref offset, end, vertexCount, face));
        }
        if (offset != end) throw FormatError.At("Extra data in reference solid faces", offset);
        polygons.AddRange(holes);
        return polygons.AsReadOnly();
    }

    private static LegacyReferencePolygon ReadSolidContour(byte[] data, ref int offset, int end, int vertexCount,
        int? outerContourIndex)
    {
        Bytes.Need(offset, sizeof(uint), end, "Reference solid contour count");
        uint count = Bytes.U32(data, offset);
        if (count < 3) throw FormatError.At("Reference solid contour has fewer than three indices", offset);
        offset += sizeof(uint);
        Bytes.Need(offset, (long)count * sizeof(uint), end, "Reference solid contour indices");
        var indices = new int[count];
        for (int i = 0; i < indices.Length; i++)
        {
            uint index = Bytes.U32(data, offset);
            if (index >= vertexCount) throw FormatError.At("Reference solid vertex index is outside the vertex list", offset);
            indices[i] = (int)index;
            offset += sizeof(uint);
        }
        return new LegacyReferencePolygon(Array.AsReadOnly(indices), outerContourIndex);
    }
}
