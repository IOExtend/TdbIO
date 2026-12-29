using System.Buffers.Binary;
using System.Text;

namespace TdbIO.Tests;

internal static partial class Synthetic
{
    internal static byte[] LegacyReferenceMeshRecord(uint id, int type = 1, int parent = 0, int lastVertex = 7)
    {
        byte[] basis = Concat(Le32(8), Le32(0),
            LegacyDoubles(0, 0, 0, 10, 0, 0, 10, 8, 0, 0, 8, 0, 2, 1, 0, 2, 3, 0, 4, 3, 0, 4, 1, 0),
            Le32(1), Le32(0), Le32(4), Le32(0), Le32(0), Le32(1), Le32(2), Le32(3),
            Le32(1), Le32(0), Le32(parent), Le32(0), Le32(1), Le32(0),
            Le32(4), Le32(0), Le32(4), Le32(5), Le32(6), Le32(lastVertex));
        byte[] extras = type switch
        {
            4 => Floats(0, 0, 1, 0, 1, 1, 0, 1, .2f, .125f, .2f, .375f, .4f, .375f, .4f, .125f),
            5 => LegacyDoubles(0, 0, -1, 0, 0, -1, 0, 0, -1, 0, 0, -1,
                0, 0, -1, 0, 0, -1, 0, 0, -1, 0, 0, -1),
            _ => [],
        };
        return LegacyReferenceRecord(id, Concat(Le32(type), Le32(basis.Length), basis, extras));
    }

    internal static byte[] LegacyReferenceLayerRecord(uint id, string name, uint state)
        => LegacyReferenceRecord(id, Concat(Le32(name.Length), Encoding.Unicode.GetBytes(name), Le32(state)));

    internal static byte[] LegacyReferenceCurvesRecord(uint id, double? envelope = null, int arcSize = 88)
    {
        byte[] primitives = Concat(
            Le32(2), Le32(48), LegacyDoubles(0, 0, 0, 1.234567890123, 0, 0),
            Le32(2), Le32(48), LegacyDoubles(3, 4, 5, 3, 4, 5),
            Le32(4), Le32(arcSize), LegacyDoubles(0, 0, 0, 2.34567890123, 0, 0, 1, 1, 0, 0, -Math.PI / 2));
        byte[] payload = envelope is double radius
            ? Concat(Le32(1), Le32(1), Le32(primitives.Length), primitives, LegacyDoubles(radius))
            : Concat(Le32(1), Le32(primitives.Length), primitives, Le32(0));
        return LegacyReferenceRecord(id, Concat(Le32(envelope.HasValue ? 3 : 2), Le32(payload.Length), payload));
    }

    internal static byte[] LegacyReferenceDrawableRecord(uint id, uint material, uint layer, uint owner)
        => LegacyReferenceRecord(id, Concat(Le32(material), Le32(layer), Le32(owner)));

    internal static byte[] LegacyReferenceZKitMeshRecord(uint id, ushort lastTriangleCorner = 2,
        ushort[]? firstEdgeValues = null, ushort[]? secondEdgeValues = null, byte[]? trailer = null)
        => LegacyReferenceRecord(id, Concat(
            Le32(1), LegacyDoubles(10, 20, 30), Le32(3), Le32(2), Le32(3), Le32(3), Le32(4),
            Le32((firstEdgeValues?.Length ?? 0) / 2), Le32((secondEdgeValues?.Length ?? 0) / 2),
            Floats(0, 0, 0, 2, 0, 0, 0, 3, 0), Floats(0, 1, 0, 0, 0, 1),
            U16Values(1, 0, 1, 1, 0, 2), U16Values(0, 1, lastTriangleCorner), U16Values(0, 1, 2, 2),
            U16Values(firstEdgeValues ?? []), U16Values(secondEdgeValues ?? []), trailer ?? new byte[12]));

    internal static byte[] LegacyReferenceZKitGridRecord(uint id, bool movedEndpoint = false, bool swappedEndpoints = false)
        => LegacyReferenceRecord(id, Concat(
            Le32(1), LegacyDoubles(-0.75, -6.5, 13), Le32(4), Le32(0), Le32(0), Le32(0), Le32(4), Le32(0), Le32(0),
            Floats(0, 0, 0, 0, 3, 0, 1, 1, 0, movedEndpoint ? -1.01f : -1, 1, 0),
            swappedEndpoints ? U16Values(3, 1, 2, 0) : U16Values(3, 2, 1, 0), new byte[12]));

    internal static byte[] LegacyReferenceZKitAxisTrailer(double diameter, params float[] endpointOffsets)
        => Concat(Le32(2), LegacyDoubles(diameter), Floats(endpointOffsets));

    internal static byte[] LegacyReferenceCrossedContourMesh(uint id)
    {
        byte[] mesh = Concat(Le32(7), Le32(0),
            LegacyDoubles(0, 0, 0, 2, 2, 0, 0, 2, 0, 2, 0, 0, 0, 0, 1, 2, 0, 1, 0, 2, 1),
            Le32(2), Le32(0),
            Le32(3), Le32(0), Le32(4), Le32(5), Le32(6),
            Le32(4), Le32(0), Le32(0), Le32(1), Le32(2), Le32(3),
            Le32(0), Le32(0));
        return LegacyReferenceRecord(id, Concat(Le32(1), Le32(mesh.Length), mesh));
    }

    internal static byte[] LegacyReferenceZKitCrossedContourRecord(uint id, bool displaced = false,
        bool degenerate = false, bool alternateDiagonal = false, float firstVertexX = 0, ushort[]? definitionEdges = null)
    {
        ushort[] indices = degenerate ? [4, 5, 6, 0, 0, 0]
            : alternateDiagonal ? [4, 5, 6, 0, 3, 1, 0, 1, 2]
            : [4, 5, 6, 0, 3, 2, 3, 1, 2];
        return LegacyReferenceRecord(id, Concat(
            Le32(1), LegacyDoubles(displaced ? 2.25 : 1.25, -7.5, 13),
            Le32(7), Le32(1), Le32(7), Le32(indices.Length), Le32(0), Le32((definitionEdges?.Length ?? 0) / 2), Le32(0),
            Floats(firstVertexX, 0, 0, -2, 2, 0, -2, 0, 0, 0, 2, 0, 0, 0, 1, 0, 2, 1, -2, 0, 1),
            Floats(0, 0, 1), U16Values(0, 0, 0, 1, 0, 2, 0, 3, 0, 4, 0, 5, 0, 6),
            U16Values(indices), U16Values(definitionEdges ?? []), new byte[12]));
    }

    internal static byte[] LegacyReferenceTexturedSeamRecord(uint id, double? boundaryVertexY = null)
    {
        byte[] vertices = LegacyDoubles(0, 0, 0, 1, 0, 0, 0, 1, 0, 1, 0, 0, 0, 1, 0, 1, 1, 0);
        byte[] first = Concat(Le32(3), Le32(0), Le32(0), Le32(1), Le32(2));
        byte[] uvs = Floats(0, 0, .5f, 0, 0, .5f, 1, 0, .5f, .5f, 1, .5f);
        if (boundaryVertexY is double y)
        {
            vertices = Concat(vertices, LegacyDoubles(.5, y, 0));
            first = Concat(Le32(4), Le32(0), Le32(0), Le32(6), Le32(1), Le32(2));
            uvs = Concat(uvs, Floats(.1f, .1f));
        }
        byte[] body = Concat(Le32(vertices.Length / 24), Le32(0), vertices, Le32(2), Le32(0), first,
            Le32(3), Le32(0), Le32(3), Le32(5), Le32(4), Le32(0), Le32(0));
        return LegacyReferenceRecord(id, Concat(Le32(4), Le32(body.Length), body, uvs));
    }

    internal static byte[] LegacyReferenceZKitTexturedSeamRecord(uint id, ushort[] indices, ushort[]? sourceEdges = null) =>
        LegacyReferenceRecord(id, Concat(
            Le32(1), LegacyDoubles(1.25, -7.5, 13),
            Le32(sourceEdges == null ? 4 : 5), Le32(1), Le32(4), Le32(indices.Length), Le32(0),
            Le32((sourceEdges?.Length ?? 0) / 2), Le32(0),
            Floats(0, 0, 0, 0, 1, 0, -1, 0, 0, -1, 1, 0),
            sourceEdges == null ? [] : Floats(0, .5f, 0),
            Floats(0, 0, 1), U16Values(0, 0, 0, 1, 0, 2, 0, 3), U16Values(indices),
            U16Values(sourceEdges ?? []), new byte[12]));

    internal static byte[] LegacyReferenceTexturedConcaveMesh(uint id, double cornerHeight, bool tilted = false)
    {
        double baseHeight = tilted ? 1 : 0, lowHeight = tilted ? .7f : 0;
        byte[] body = Concat(Le32(7), Le32(0),
            LegacyDoubles(0, 0, baseHeight, 2, 0, baseHeight, 1, -.25, cornerHeight, 1, -1, lowHeight,
                0, 0, baseHeight, 2, 0, baseHeight, 1, 0, baseHeight + 1),
            Le32(2), Le32(0), Le32(4), Le32(0), Le32(0), Le32(3), Le32(1), Le32(2),
            Le32(3), Le32(0), Le32(4), Le32(5), Le32(6), Le32(0), Le32(0));
        return LegacyReferenceRecord(id, Concat(Le32(4), Le32(body.Length), body,
            Floats(0, 0, .5f, 0, .25f, .125f, .25f, .5f, .5f, 0, 1, 0, .75f, .5f)));
    }

    internal static byte[] LegacyReferenceZKitConcaveMesh(uint id, float cornerHeight, bool tilted = false,
        float normalX = .3f)
    {
        float baseHeight = tilted ? 1 : 0, lowHeight = tilted ? .7f : 0;
        return LegacyReferenceRecord(id, Concat(Le32(1), LegacyDoubles(1.25, -7.5, 13),
            Le32(5), Le32(1), Le32(5), Le32(9), Le32(0), Le32(0), Le32(0),
            Floats(0, 0, baseHeight, 0, 2, baseHeight, .25f, 1, cornerHeight, 1, 1, lowHeight, 0, 1, baseHeight + 1),
            Floats(tilted ? normalX : 0, 0, 1), U16Values(0, 0, 0, 1, 0, 2, 0, 3, 0, 4),
            U16Values(0, 1, 2, 1, 0, 3, 0, 1, 4), new byte[12]));
    }

    internal static byte[] LegacyReferenceTexturedJunctionMesh(uint id, double offset)
    {
        byte[] body = Concat(Le32(9), Le32(0),
            LegacyDoubles(0, 0, 0, 3, 0, 0, 0, 1, 0, 1, 0, 0, 2, offset, 0, 1.5, -1, 0, 0, 0, 0, 3, 0, 0, 1, 0, 1),
            Le32(2), Le32(0), Le32(6), Le32(0), Le32(0), Le32(3), Le32(5), Le32(4), Le32(1), Le32(2),
            Le32(3), Le32(0), Le32(6), Le32(7), Le32(8), Le32(0), Le32(0));
        return LegacyReferenceRecord(id, Concat(Le32(4), Le32(body.Length), body,
            Floats(0, 0, .5f, 0, 0, .5f, .2f, .1f, .3f, .1f, .25f, .5f, .5f, 0, 1, 0, .75f, .5f)));
    }

    internal static byte[] LegacyReferenceZKitJunctionMesh(uint id, float offset) =>
        LegacyReferenceRecord(id, Concat(Le32(1), LegacyDoubles(1.25, -7.5, 13),
            Le32(7), Le32(1), Le32(7), Le32(9), Le32(0), Le32(0), Le32(0),
            Floats(0, 0, 0, 0, 3, 0, -1, 0, 0, 0, 1, 0, -offset, 2, 0, 1, 1.5f, 0, 0, 1, 1),
            Floats(0, 0, 1), U16Values(0, 0, 0, 1, 0, 2, 0, 3, 0, 4, 0, 5, 0, 6),
            U16Values(0, 1, 2, 3, 5, 4, 0, 1, 6), new byte[12]));

    internal static byte[] LegacyReferenceTexturedRetracedMesh(uint id, double offset, bool perpendicular = false)
    {
        byte[] body = Concat(Le32(9), Le32(0),
            LegacyDoubles(0, 0, 0, 3, 0, 0, 0, 3, 0, 1, 0, 0, 0, 1, 0, 2,
                perpendicular ? 0 : offset, perpendicular ? offset : 0, 0, 0, 0, 3, 0, 0, 1, 0, 1),
            Le32(2), Le32(0), Le32(8), Le32(0), Le32(0), Le32(3), Le32(1), Le32(2), Le32(4), Le32(0), Le32(5), Le32(3),
            Le32(3), Le32(0), Le32(6), Le32(7), Le32(8), Le32(0), Le32(0));
        return LegacyReferenceRecord(id, Concat(Le32(4), Le32(body.Length), body,
            Floats(0, 0, 1, 0, 0, 1, .25f, .1f, .1f, .25f, .5f, .1f, .5f, 0, 1, 0, .75f, .5f)));
    }

    internal static byte[] LegacyReferenceZKitRetracedMesh(uint id, float? boundaryOffset = null) =>
        LegacyReferenceRecord(id, Concat(Le32(1), LegacyDoubles(1.25, -7.5, 13),
            Le32(boundaryOffset.HasValue ? 7 : 4), Le32(1), Le32(4), Le32(6), Le32(0), Le32(0), Le32(0),
            Floats(0, 0, 0, 0, 3, 0, -3, 0, 0, 0, 1, 1),
            boundaryOffset is float z ? Floats(0, 1, 0, -1, 0, 0, 0, 2, z) : [],
            Floats(0, 0, 1), U16Values(0, 0, 0, 1, 0, 2, 0, 3), U16Values(0, 1, 2, 0, 1, 3), new byte[12]));

    internal static byte[] LegacyReferenceTexturedRoundedMesh(uint id, double offset)
    {
        byte[] body = Concat(Le32(7), Le32(0),
            LegacyDoubles(0, 0, 0, 3, 0, 0, 0, 3, 0, 1, offset, 0, 0, 0, 0, 3, 0, 0, 1, 0, 1),
            Le32(2), Le32(0), Le32(4), Le32(0), Le32(0), Le32(3), Le32(1), Le32(2),
            Le32(3), Le32(0), Le32(4), Le32(5), Le32(6), Le32(0), Le32(0));
        return LegacyReferenceRecord(id, Concat(Le32(4), Le32(body.Length), body,
            Floats(0, 0, .5f, 0, 0, .5f, .1f, .25f, .5f, 0, 1, 0, .75f, .5f)));
    }

    internal static byte[] LegacyReferenceZKitRoundedMesh(uint id) =>
        LegacyReferenceRecord(id, Concat(Le32(1), LegacyDoubles(3.25, -7.5, 13),
            Le32(5), Le32(1), Le32(5), Le32(9), Le32(0), Le32(0), Le32(0),
            Floats(-2, 0, 0, -2, 3, 0, -5, 0, 0, -2, 1, 0, -2, 1, 1),
            Floats(0, 0, 1), U16Values(0, 0, 0, 1, 0, 2, 0, 3, 0, 4),
            U16Values(0, 3, 1, 0, 1, 2, 0, 1, 4), new byte[12]));

    internal static byte[] LegacyReferenceTexturedCoveredHole(uint id)
    {
        byte[] body = Concat(Le32(9), Le32(0),
            LegacyDoubles(0, 0, 0, 4, 0, 0, 4, 4, 0, 0, 4, 0, 1, 1, 0, 3, 1, 0, 3, 3, 0, 1, 3, 0, 2, 1, 0),
            Le32(2), Le32(0),
            Le32(4), Le32(0), Le32(0), Le32(1), Le32(2), Le32(3),
            Le32(5), Le32(0), Le32(4), Le32(8), Le32(5), Le32(6), Le32(7),
            Le32(1), Le32(0), Le32(0), Le32(0), Le32(1), Le32(0),
            Le32(5), Le32(0), Le32(4), Le32(8), Le32(5), Le32(6), Le32(7));
        return LegacyReferenceRecord(id, Concat(Le32(4), Le32(body.Length), body,
            Floats(0, 0, 1, 0, 1, 1, 0, 1, .25f, .25f, .75f, .25f, .75f, .75f, .25f, .75f, .6f, .3f)));
    }

    internal static byte[] LegacyReferenceZKitCoveredHole(uint id, bool reversed)
    {
        ushort[] cover = reversed ? [4, 6, 5, 4, 7, 6] : [4, 5, 6, 4, 6, 7];
        return LegacyReferenceRecord(id, Concat(Le32(1), LegacyDoubles(1.25, -7.5, 13),
            Le32(8), Le32(1), Le32(8), Le32(30), Le32(0), Le32(0), Le32(0),
            Floats(0, 0, 0, 0, 4, 0, -4, 4, 0, -4, 0, 0, -1, 1, 0, -1, 3, 0, -3, 3, 0, -3, 1, 0),
            Floats(0, 0, 1), U16Values(0, 0, 0, 1, 0, 2, 0, 3, 0, 4, 0, 5, 0, 6, 0, 7),
            U16Values(0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7),
            U16Values(cover), new byte[12]));
    }

    internal static byte[] LegacyReferenceTexturedPatch(uint id, bool folded)
    {
        byte[] points = folded
            ? LegacyDoubles(0, 0, 0, 4, 0, 0, 3, -1, 0, 1, -2, 0, 5, -3, 0)
            : LegacyDoubles(0, 0, 0, 4, 0, 0, 4, 3, 0, 2, 1, 0, 0, 3, 0);
        byte[] ring = folded
            ? Concat(Le32(0), Le32(3), Le32(4), Le32(1), Le32(2))
            : Concat(Le32(0), Le32(1), Le32(2), Le32(3), Le32(4));
        byte[] body = Concat(Le32(8), Le32(0), points, LegacyDoubles(0, 0, 0, 4, 0, 0, 1, 0, 1),
            Le32(2), Le32(0), Le32(5), Le32(0), ring,
            Le32(3), Le32(0), Le32(5), Le32(6), Le32(7), Le32(0), Le32(0));
        return LegacyReferenceRecord(id, Concat(Le32(4), Le32(body.Length), body,
            Floats(0, 0, .5f, 0, .4f, .25f, .125f, .5f, .6f, .75f, .5f, 0, 1, 0, .75f, .5f)));
    }

    internal static byte[] LegacyReferenceZKitPatch(uint id, bool folded, bool corroborated, bool zeroNormal)
    {
        byte[] points = folded
            ? Floats(0, 0, 0, 0, 4, 0, 1, 3, 0, 2, 1, 0, 3, 5, 0, 0, 1, 1)
            : Floats(0, 0, 0, 0, 4, 0, -3, 4, 0, -1, 2, 0, -3, 0, 0, 0, 1, 1);
        bool differentNormal = folded && !corroborated && !zeroNormal;
        ushort[] indices = folded ? [0, 1, 2, 1, 0, 3, 3, 4, 1, 0, 1, 5] : [1, 2, 3, 0, 3, 4, 0, 1, 5];
        bool hasEdge = !folded && corroborated;
        return LegacyReferenceRecord(id, Concat(Le32(1), LegacyDoubles(1.25, -7.5, 13),
            Le32(6), Le32(differentNormal ? 2 : 1), Le32(6), Le32(indices.Length), Le32(0), Le32(hasEdge ? 2 : 0), Le32(0),
            points, differentNormal ? Floats(0, 0, 1, 0, 1, 0) : Floats(0, 0, zeroNormal ? 0 : 1),
            U16Values(0, 0, 0, 1, 0, 2, 0, 3, differentNormal ? (ushort)1 : (ushort)0, 4, 0, 5),
            U16Values(indices), hasEdge ? U16Values(0, 0, 1, 0) : [], new byte[12]));
    }

    internal static byte[] LegacyReferenceZKitPathRecord(uint id)
        => LegacyReferenceRecord(id, Concat(Le32(3), Le32(1), Le32(2),
            Le32(1), LegacyDoubles(1, 0, 0, 4, 0, 0),
            Le32(3), LegacyDoubles(0, 0, 0, 1, 0, 0, 1, 1, 0, 0, Math.PI / 2), LegacyDoubles(0.125)));

    private static byte[] U16Values(params ushort[] values)
    {
        byte[] result = new byte[values.Length * sizeof(ushort)];
        for (int index = 0; index < values.Length; index++)
            BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(index * sizeof(ushort)), values[index]);
        return result;
    }

    internal static byte[] LegacyReferenceMaterialRecord(uint id, byte[] rgba, int texture = -1) =>
        LegacyReferenceRecord(id, Concat(rgba, new byte[9], Le32(texture), new byte[12]));

    internal static byte[] LegacyReferenceImageRecord(uint id, byte[] data)
        => LegacyReferenceRecord(id, Concat(Le32(1), Le32(data.Length), data));

    internal static byte[] LegacyReferenceInstanceRecord(uint definition, uint materialId, uint layerId, uint objectId,
        double scale = 1, double? zScale = null)
        => LegacyReferenceRecord(definition, Concat(Le32(materialId), Le32(layerId), Le32(objectId),
            LegacyDoubles(1.25, -7.5, 13, 0, scale, 0, -scale, 0, 0, 0, 0, zScale ?? scale), new byte[12]));

    internal static byte[] LegacyReferenceObjectRecord(uint id, string? ifcGlobalId, params uint[] geometryKeys)
    {
        byte[] identity = new byte[96];
        Le32(96).CopyTo(identity, 0);
        Le32(ifcGlobalId == null ? 1 : 2).CopyTo(identity, 4);
        if (ifcGlobalId != null) Ascii(ifcGlobalId).CopyTo(identity, 12);
        return LegacyReferenceRecord(id, Concat(Le32(id), new byte[56], Le32(geometryKeys.Length),
            Concat(geometryKeys.Select(Le32).ToArray()), identity));
    }

    internal static byte[] LegacyReferenceOrientedBoundsRecord(uint id, string? ifcGlobalId,
        LegacyReferenceOrientedBounds bounds, bool extended = false, LegacyReferenceObjectMeasurements measurements = default,
        double[]? diagonalOffsets = null)
    {
        byte[] foreign = LegacyReferenceObjectRecord(id, ifcGlobalId, 7, 9);
        var (volume, centroid, center) = measurements;
        byte[] prefix = extended
            ? Concat(Le32(0), Le32(124), Le32(2), LegacyDoubles(volume, centroid.X, centroid.Y, centroid.Z),
                diagonalOffsets is null ? new byte[64] : LegacyDoubles(diagonalOffsets),
                LegacyDoubles(center.X, center.Y, center.Z))
            : new byte[8];
        var (origin, axisX, axisZ, min, max) = bounds;
        return LegacyReferenceRecord(id, Concat(foreign[8..], prefix,
            LegacyDoubles(origin.X, origin.Y, origin.Z, axisX.X, axisX.Y, axisX.Z, axisZ.X, axisZ.Y, axisZ.Z,
                min.X, max.X, min.Y, max.Y, min.Z, max.Z), Le32(5)));
    }

    internal static byte[] LegacyReferenceIdentityAttributeRecord(uint id, uint objectId, string globalId, string tag = "GUID")
        => LegacyReferenceRecord(id, Concat(Le32(objectId), Le32(1), LegacyAttributeText(tag), LegacyAttributeText(globalId)));

    internal static byte[] LegacyReferenceNameRecord(uint id, uint objectId, string name)
        => LegacyReferenceRecord(id, Concat(Le32(objectId), Le32(29), LegacyAttributeText(name), new byte[96]));

    internal static byte[] LegacyReferenceLabelRecord(uint id, uint objectId, string name, string description, string objectType)
        => LegacyReferenceRecord(id, Concat(Le32(objectId), Le32(31), LegacyAttributeText("Author 🟦"),
            new byte[12 * sizeof(uint) + 21], LegacyAttributeText(name), LegacyAttributeText(description), LegacyAttributeText(objectType)));

    internal static byte[] LegacyReferenceObjectMaterialRecord(uint id, uint objectId, string name)
        => LegacyReferenceRecord(id, Concat(Le32(objectId), Le32(33), LegacyAttributeText(name), [0], Le32(-1)));

    internal static byte[] LegacyReferenceCalculatedGeometryRecord(uint id, uint objectId, double volume, double area,
        double x, double y, double z, byte isSolid)
        => LegacyReferenceRecord(id, Concat(Le32(objectId), Le32(39), LegacyDoubles(volume, area, x, y, z), [isSolid]));

    internal static byte[] LegacyReferenceGridAxisRecord(uint id, uint objectId, string label, ModelVector3D start, ModelVector3D end)
        => LegacyReferenceRecord(id, Concat(Le32(objectId), Le32(35), LegacyAttributeText(label),
            Le32(0), Le32(1), LegacyDoubles(start.X, start.Y, start.Z, end.X, end.Y, end.Z)));

    internal static byte[] LegacyReferenceGridDefinitionRecord(uint id, params TrimBimLineSegment[] segments)
    {
        byte[] lines = Concat(segments.Select(segment => Concat(Le32(2), Le32(48),
            LegacyDoubles(segment.Start.X, segment.Start.Y, segment.Start.Z, segment.End.X, segment.End.Y, segment.End.Z))).ToArray());
        byte[] body = Concat(Le32(1), Le32(lines.Length), lines, Le32(0));
        return LegacyReferenceRecord(id, Concat(Le32(2), Le32(body.Length), body));
    }

    internal static byte[] LegacyReferenceCoordinateReferenceRecord(uint id, uint objectId, TrimBimCoordinateReference reference)
        => LegacyReferenceRecord(id, Concat(Le32(objectId), Le32(40),
            LegacyDoubles(reference.MapOrigin.X, reference.MapOrigin.Y, reference.MapOrigin.Z, reference.XAxisAbscissa,
                reference.XAxisOrdinate, reference.Scale),
            LegacyAttributeText(reference.CrsName ?? ""), LegacyAttributeText(reference.Description ?? ""),
            LegacyAttributeText(reference.GeodeticDatum ?? ""), LegacyAttributeText(reference.VerticalDatum ?? ""),
            LegacyAttributeText(reference.MapProjection ?? ""), LegacyAttributeText(reference.MapZone ?? ""),
            LegacyAttributeText(reference.MapUnit ?? ""),
            LegacyDoubles(reference.MetresPerMapUnit, reference.WorldOrigin.X, reference.WorldOrigin.Y, reference.WorldOrigin.Z)));

    internal static byte[] LegacyReferenceCircularHollowExtrusionRecord(uint id, uint objectId, double radius = 125,
        double thickness = 2, string profileName = "")
        => LegacyReferenceExtrusionRecord(id, objectId, 4, profileName, radius, thickness);

    internal static byte[] LegacyReferenceCircularExtrusionRecord(uint id, uint objectId, double radius = 80, string profileName = "")
        => LegacyReferenceExtrusionRecord(id, objectId, 5, profileName, radius);

    internal static byte[] LegacyReferenceRectangularExtrusionRecord(uint id, uint objectId, double xDimension = 240,
        double yDimension = 80, string profileName = "")
        => LegacyReferenceExtrusionRecord(id, objectId, 10, profileName, xDimension, yDimension);

    internal static byte[] LegacyReferenceISectionExtrusionRecord(uint id, uint objectId, string profileName = "",
        double webThickness = 8, double rootRadius = 16)
        => LegacyReferenceExtrusionRecord(id, objectId, 7, profileName, 200, 375, webThickness, 12, rootRadius);

    internal static byte[] LegacyReferenceAngleExtrusionRecord(uint id, uint objectId, string profileName = "",
        double thickness = 8, double rootRadius = 10)
        => LegacyReferenceExtrusionRecord(id, objectId, 8, profileName, 100, 75, thickness, rootRadius, 0, 0);

    internal static byte[] LegacyReferenceChannelExtrusionRecord(uint id, uint objectId, string profileName = "",
        double flangeThickness = 12, double rootRadius = 9)
        => LegacyReferenceExtrusionRecord(id, objectId, 12, profileName, 175, 80, 7, flangeThickness, rootRadius,
            double.NaN, -2);

    internal static byte[] LegacyReferenceCustomExtrusionRecord(uint id, uint objectId, string profileName = "")
        => LegacyReferenceRecord(id, Concat(Le32(objectId), Le32(14),
            LegacyDoubles(1250, -500, 3000, 0, 1, 0, 6000, 0, -8000), LegacyAttributeText(profileName),
            Le32(0), Le32(1), Le32(1), LegacyDoubles(0, 0, 0, 0, 1, 0, 0, 0)));

    private static byte[] LegacyReferenceExtrusionRecord(uint id, uint objectId, uint kind, string profileName,
        params double[] dimensions)
        => LegacyReferenceRecord(id, Concat(Le32(objectId), Le32(kind), LegacyDoubles(1250, -500, 3000, 0, 1, 0, 6000, 0, -8000),
            LegacyAttributeText(profileName), LegacyDoubles(dimensions)));

    internal static byte[] LegacyReferenceProjectRecord(uint id, string ifcGlobalId)
        => LegacyTypedReferenceObjectRecord(id, ifcGlobalId, 91);

    internal static byte[] LegacyTypedReferenceObjectRecord(uint id, string? ifcGlobalId, uint type,
        double? elevation = null, double x = 0)
    {
        byte[] record = LegacyReferenceObjectRecord(id, ifcGlobalId);
        Le32(2).CopyTo(record, 8 + 52);
        Le32(type).CopyTo(record, 8 + 56);
        return elevation.HasValue ? LegacyReferenceRecord(id, Concat(record[8..], new byte[8],
            LegacyDoubles(x, 0, elevation.Value, 1, 0, 0, 0, 0, 1), new byte[52])) : record;
    }

    internal static byte[] LegacyReferencePropertySetRecord(uint id, uint objectId, string name, params byte[][] properties)
        => LegacyReferenceRecord(id, Concat(Le32(objectId), Le32(30), new byte[22],
            LegacyAttributeText(name), Le32(0), Le32(properties.Length), Concat(properties)));

    internal static byte[] LegacyReferenceProperty(string name, uint kind, byte[] value, string description = "")
        => Concat(Le32(1), LegacyAttributeText(name), LegacyAttributeText(description), Le32(kind), value);

    internal static byte[] LegacyReferenceTextProperty(string name, string value)
        => LegacyReferenceProperty(name, 1, LegacyAttributeText(value));

    internal static byte[] LegacyReferenceNumberProperty(string name, uint kind, double value)
        => LegacyReferenceProperty(name, kind, LegacyDoubles(value));

    private static byte[] LegacyAttributeText(string value) => Concat(Le32(value.Length), Encoding.Unicode.GetBytes(value));

    internal static byte[] LegacyReferenceRelationRecord(uint id, uint kind, uint parent, uint child)
        => LegacyReferenceRecord(id, Concat(Le32(kind), Le32(parent), Le32(child)));

    internal static byte[] LegacyReferenceRecord(uint id, byte[] body) => Concat(Le32(id), Le32(body.Length), body);

    private static byte[] LegacyDoubles(params double[] coordinates)
    {
        var bytes = new byte[coordinates.Length * sizeof(double)];
        for (int i = 0; i < coordinates.Length; i++)
            BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(i * sizeof(double)), coordinates[i]);
        return bytes;
    }
}
