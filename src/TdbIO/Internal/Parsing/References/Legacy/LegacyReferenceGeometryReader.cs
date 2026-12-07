using static TdbIO.Internal.LegacyReferenceCacheReader;

namespace TdbIO.Internal;

internal static partial class LegacyReferenceRecordReader
{
    public static LegacyReferenceDefinitionsDocument ReadDefinitions(byte[] data)
    {
        var meshes = new List<LegacyReferenceMesh>();
        var curves = new List<LegacyReferenceCurveSet>();
        var ids = new HashSet<uint>();
        int unsupported = 0;
        foreach (var (id, body, size) in ReadRecords(data))
        {
            if (size < 8) throw FormatError.At("Missing reference geometry definition header", body);
            if (!ids.Add(id)) throw FormatError.At("Duplicate reference geometry definition ID", body - RecordHeaderSize);
            uint type = Bytes.U32(data, body), baseSize = Bytes.U32(data, body + 4);
            if (baseSize > size - 8) throw FormatError.At("Invalid reference geometry definition length", body + 4);
            if (type is 1 or 4 or 5) meshes.Add(ReadMesh(data, id, type, body, body + 8 + (int)baseSize, body + size));
            else if (type is 2 or 3 && ReadCurveSet(data, id, type == 3, body, body + size, baseSize) is { } curveSet)
                curves.Add(curveSet);
            else unsupported++;
        }
        return new LegacyReferenceDefinitionsDocument(meshes.AsReadOnly(), curves.AsReadOnly(), unsupported);
    }

    public static LegacyReferenceTexturesDocument ReadTextures(byte[] data)
    {
        var textures = new List<LegacyReferenceTexture>();
        var ids = new HashSet<uint>();
        foreach (var (id, body, size) in ReadRecords(data))
        {
            if (size < 8 || Bytes.U32(data, body + 4) != size - 8)
                throw FormatError.At("Invalid reference cache image length", body);
            if (!ids.Add(id)) throw FormatError.At("Duplicate reference cache image ID", body - RecordHeaderSize);
            textures.Add(new LegacyReferenceTexture(id, data.AsMemory(body + 8, size - 8)));
        }
        return new LegacyReferenceTexturesDocument(textures.AsReadOnly());
    }

    private static LegacyReferenceMesh ReadMesh(byte[] data, uint id, uint type, int body, int baseEnd, int end)
    {
        const int vectorSize = 3 * sizeof(double);
        Bytes.Need(body, 16, baseEnd, "Reference mesh header");
        uint count = Bytes.U32(data, body + 8);
        int offset = body + 16;
        Bytes.Need(offset, (long)count * vectorSize, baseEnd, "Reference mesh vertices");
        var vertices = ReadVectors(data, offset, (int)count);
        offset += vertices.Length * vectorSize;

        var polygons = new List<LegacyReferencePolygon>();
        int outerCount = ReadContours(data, ref offset, baseEnd, vertices.Length, polygons, null);
        Bytes.Need(offset, 8, baseEnd, "Reference mesh hole groups");
        uint groups = Bytes.U32(data, offset);
        offset += 8;
        for (int group = 0; group < groups; group++)
        {
            Bytes.Need(offset, 16, baseEnd, "Reference mesh hole group");
            uint parent = Bytes.U32(data, offset);
            if (parent >= outerCount) throw FormatError.At("Reference mesh hole has an invalid outer contour index", offset);
            offset += 8;
            ReadContours(data, ref offset, baseEnd, vertices.Length, polygons, (int)parent);
        }
        if (offset != baseEnd) throw FormatError.At("Extra data in reference mesh contours", offset);

        var mesh = new LegacyReferenceMesh(id, Array.AsReadOnly(vertices), polygons.AsReadOnly());
        int extraStride = type == 4 ? 8 : type == 5 ? vectorSize : 0;
        if (end - baseEnd != (long)count * extraStride)
            throw FormatError.At("Invalid reference mesh vertex attribute length", baseEnd);
        if (type == 4)
        {
            var coordinates = new TrimBimTextureCoordinate[vertices.Length];
            for (int i = 0; i < coordinates.Length; i++)
            {
                int position = baseEnd + i * extraStride;
                float u = Bytes.F32(data, position), v = Bytes.F32(data, position + sizeof(float));
                if (!float.IsFinite(u) || !float.IsFinite(v))
                    throw FormatError.At("Non-finite reference mesh texture coordinates", position);
                coordinates[i] = new TrimBimTextureCoordinate(u, v);
            }
            return mesh with { TextureCoordinates = Array.AsReadOnly(coordinates) };
        }
        return type == 5 ? mesh with { Normals = Array.AsReadOnly(ReadVectors(data, baseEnd, vertices.Length)) } : mesh;
    }

    private static ModelVector3D[] ReadVectors(byte[] data, int offset, int count)
    {
        var values = new ModelVector3D[count];
        for (int i = 0; i < count; i++)
            values[i] = ReadVector(data, offset + i * 3 * sizeof(double));
        return values;
    }

    private static int ReadContours(byte[] data, ref int offset, int limit, int vertices,
        List<LegacyReferencePolygon> polygons, int? parent)
    {
        Bytes.Need(offset, 8, limit, "Reference mesh contour list");
        uint count = Bytes.U32(data, offset);
        offset += 8;
        for (int i = 0; i < count; i++)
        {
            Bytes.Need(offset, 8, limit, "Reference mesh contour");
            uint size = Bytes.U32(data, offset);
            offset += 8;
            Bytes.Need(offset, (long)size * sizeof(uint), limit, "Reference mesh contour indices");
            var indices = new int[size];
            for (int index = 0; index < indices.Length; index++)
            {
                uint value = Bytes.U32(data, offset);
                if (value >= vertices) throw FormatError.At("Reference mesh vertex index is outside the vertex list", offset);
                indices[index] = (int)value;
                offset += sizeof(uint);
            }
            polygons.Add(new LegacyReferencePolygon(Array.AsReadOnly(indices), parent));
        }
        return (int)count;
    }
}
