namespace TdbIO.Internal;

internal static partial class LegacyReferenceCacheReader
{
    private const int DrawableLinkSize = 3 * sizeof(uint);
    private const int ZKitMeshHeaderSize = 56;
    private const int ZKitAxisEnvelopeSize = 36;

    public static LegacyReferenceDrawablesDocument ReadDrawables(byte[] data)
    {
        var links = new List<LegacyReferenceDrawableLink>();
        var ids = new HashSet<uint>();
        foreach (var (id, body, size) in ReadRecords(data))
        {
            if (size != DrawableLinkSize) throw FormatError.At("Invalid reference drawable link size", body - 4);
            if (!ids.Add(id)) throw FormatError.At("Duplicate reference drawable link ID", body - RecordHeaderSize);
            links.Add(new LegacyReferenceDrawableLink(id, Bytes.U32(data, body), Bytes.U32(data, body + 4),
                Bytes.U32(data, body + 8)));
        }
        return new LegacyReferenceDrawablesDocument(links.AsReadOnly());
    }

    public static LegacyReferenceZKitDocument ReadZKit(byte[] data)
    {
        var meshes = new List<LegacyReferenceZKitMesh>();
        var curves = new List<LegacyReferenceCurveSet>();
        var ids = new HashSet<uint>();
        int unsupported = 0;
        foreach (var (id, body, size) in ReadRecords(data))
        {
            int end = body + size;
            Bytes.Need(body, sizeof(uint), end, "ZKit drawable kind");
            if (!ids.Add(id)) throw FormatError.At("Duplicate ZKit drawable ID", body - RecordHeaderSize);
            uint kind = Bytes.U32(data, body);
            if (kind == 1) meshes.Add(ReadZKitMesh(data, id, body, end));
            else if (kind == 3 && ReadZKitPath(data, id, body, end) is { } path) curves.Add(path);
            else unsupported++;
        }
        return new LegacyReferenceZKitDocument(meshes.AsReadOnly(), curves.AsReadOnly(), unsupported);
    }

    private static LegacyReferenceZKitMesh ReadZKitMesh(byte[] data, uint id, int body, int end)
    {
        Bytes.Need(body, ZKitMeshHeaderSize, end, "ZKit mesh header");
        var origin = ReadVector(data, body + 4);
        uint vertices = Bytes.U32(data, body + 28), normals = Bytes.U32(data, body + 32);
        uint corners = Bytes.U32(data, body + 36), triangleIndices = Bytes.U32(data, body + 40);
        uint lineIndices = Bytes.U32(data, body + 44);
        uint firstEdgePairs = Bytes.U32(data, body + 48), secondEdgePairs = Bytes.U32(data, body + 52);
        int offset = body + ZKitMeshHeaderSize;
        long packedSize = 12L * ((long)vertices + normals) + 4L * ((long)corners + firstEdgePairs + secondEdgePairs)
            + 2L * ((long)triangleIndices + lineIndices);
        Bytes.Need(offset, packedSize, end, "ZKit mesh buffers");
        if (end - offset - packedSize is not (12 or ZKitAxisEnvelopeSize))
            throw FormatError.At("Invalid ZKit mesh trailer size", offset + packedSize);
        if (triangleIndices % 3 != 0) throw FormatError.At("Invalid ZKit triangle index count", body + 40);
        if (lineIndices % 2 != 0) throw FormatError.At("Invalid ZKit line index count", body + 44);
        // The header counts vertex/normal pairs. Each edge contains two pairs.
        if (firstEdgePairs % 2 != 0) throw FormatError.At("Invalid first ZKit edge pair count", body + 48);
        if (secondEdgePairs % 2 != 0) throw FormatError.At("Invalid second ZKit edge pair count", body + 52);

        var points = ReadZKitVectors(data, ref offset, (int)vertices);
        var directions = ReadZKitVectors(data, ref offset, (int)normals);
        var pairs = new LegacyReferenceZKitCorner[(int)corners];
        for (int i = 0; i < pairs.Length; i++)
        {
            ushort normal = Bytes.U16(data, offset), vertex = Bytes.U16(data, offset + 2);
            if (normal >= normals || vertex >= vertices)
                throw FormatError.At("ZKit corner index is outside the normal or vertex list", offset);
            pairs[i] = new LegacyReferenceZKitCorner(vertex, normal);
            offset += 4;
        }

        var triangles = ReadZKitIndices(data, ref offset, (int)triangleIndices, corners);
        var lines = ReadZKitIndices(data, ref offset, (int)lineIndices, vertices);
        var firstEdges = ReadZKitEdges(data, ref offset, (int)(firstEdgePairs / 2), vertices, normals);
        var secondEdges = ReadZKitEdges(data, ref offset, (int)(secondEdgePairs / 2), vertices, normals);
        var envelope = ReadZKitAxisEnvelope(data, offset, end - offset);
        return new LegacyReferenceZKitMesh(id, origin, Array.AsReadOnly(points), Array.AsReadOnly(directions),
            Array.AsReadOnly(pairs), Array.AsReadOnly(triangles), Array.AsReadOnly(lines))
        {
            FirstEdges = firstEdges,
            SecondEdges = secondEdges,
            AxisEnvelope = envelope,
            UnparsedTrailer = envelope is null ? data.AsSpan(offset, end - offset).ToArray() : default,
        };
    }

    private static LegacyReferenceZKitAxisEnvelope? ReadZKitAxisEnvelope(byte[] data, int offset, int size)
    {
        if (size != ZKitAxisEnvelopeSize || Bytes.U32(data, offset) != 2) return null;

        double diameter = Bytes.F64(data, offset + 4);
        var start = ReadZKitVector(data, offset + 12);
        var end = ReadZKitVector(data, offset + 24);
        if (!double.IsFinite(diameter) || diameter < 0 || !IsFinite(start) || !IsFinite(end))
            return null;
        return new LegacyReferenceZKitAxisEnvelope(start, end, diameter);
    }

    private static IReadOnlyList<LegacyReferenceZKitEdge> ReadZKitEdges(byte[] data, ref int offset, int count,
        uint vertices, uint normals)
    {
        if (count == 0) return [];
        var edges = new LegacyReferenceZKitEdge[count];
        for (int index = 0; index < edges.Length; index++)
        {
            ushort firstVertex = Bytes.U16(data, offset), firstNormal = Bytes.U16(data, offset + 2);
            ushort secondVertex = Bytes.U16(data, offset + 4), secondNormal = Bytes.U16(data, offset + 6);
            if (firstVertex >= vertices || secondVertex >= vertices)
                throw FormatError.At("ZKit edge index is outside the vertex list", offset);
            if (firstNormal >= normals || secondNormal >= normals)
                throw FormatError.At("ZKit edge index is outside the normal list", offset);
            edges[index] = new LegacyReferenceZKitEdge(firstVertex, firstNormal, secondVertex, secondNormal);
            offset += 4 * sizeof(ushort);
        }
        return Array.AsReadOnly(edges);
    }

    private static ModelVector3D[] ReadZKitVectors(byte[] data, ref int offset, int count)
    {
        var vectors = new ModelVector3D[count];
        for (int index = 0; index < vectors.Length; index++)
        {
            var vector = ReadZKitVector(data, offset);
            if (!IsFinite(vector)) throw FormatError.At("Non-finite ZKit mesh vector", offset);
            vectors[index] = vector;
            offset += 12;
        }
        return vectors;
    }

    private static ModelVector3D ReadZKitVector(byte[] data, int offset) =>
        new(Bytes.F32(data, offset), Bytes.F32(data, offset + 4), Bytes.F32(data, offset + 8));

    private static ushort[] ReadZKitIndices(byte[] data, ref int offset, int count, uint bound)
    {
        var indices = new ushort[count];
        for (int index = 0; index < indices.Length; index++)
        {
            ushort value = Bytes.U16(data, offset);
            if (value >= bound) throw FormatError.At("ZKit geometry index is outside its vertex or corner list", offset);
            indices[index] = value;
            offset += sizeof(ushort);
        }
        return indices;
    }

    private static LegacyReferenceCurveSet? ReadZKitPath(byte[] data, uint id, int body, int end)
    {
        int tail = end - sizeof(double);
        Bytes.Need(body, 12, tail, "ZKit path header");
        if (Bytes.U32(data, body + 4) != 1) return null;

        uint count = Bytes.U32(data, body + 8);
        int offset = body + 12;
        var segments = new List<TrimBimLineSegment>();
        var arcs = new List<LegacyReferenceCircularArc>();
        for (uint index = 0; index < count; index++)
        {
            Bytes.Need(offset, sizeof(uint), tail, "ZKit path primitive");
            uint kind = Bytes.U32(data, offset);
            offset += sizeof(uint);
            switch (kind)
            {
                case 1:
                    Bytes.Need(offset, 48, tail, "ZKit path segment");
                    segments.Add(new TrimBimLineSegment(ReadVector(data, offset), ReadVector(data, offset + 24)));
                    offset += 48;
                    break;
                case 3:
                    Bytes.Need(offset, 88, tail, "ZKit path arc");
                    arcs.Add(ReadCircularArc(data, offset));
                    offset += 88;
                    break;
                default:
                    return null;
            }
        }
        if (offset != tail) throw FormatError.At("Extra data in ZKit path", offset);
        double radius = Bytes.F64(data, tail);
        if (!double.IsFinite(radius) || radius < 0) throw FormatError.At("Invalid ZKit envelope radius", tail);
        return new LegacyReferenceCurveSet(id, segments.AsReadOnly(), arcs.AsReadOnly()) { EnvelopeRadius = radius };
    }
}
