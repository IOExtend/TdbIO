using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class LegacyReferenceSolidsTests
{
    private const uint Owner = 85;
    private static readonly ModelVector3D[] Vertices =
    [
        new(1.25, 2.5, -1), new(8, 2.5, -1), new(8, 10, -1), new(1.25, 10, -1),
        new(3, 4, -1), new(3, 6, -1), new(5, 4, -1), new(7, 7, 9),
    ];

    [Fact]
    public void ReadsKeysVerticesAndHoleOwnersInBothKnownLayouts()
    {
        byte[] first = Record(10, 2, Mesh(Vertices, Face([0, 1, 2, 3], [4, 5, 6]),
            Face([1, 7, 2], [5, 6, 4], [4, 6, 5])));
        byte[] second = Record(11, 3, Mesh(Vertices, Face([0, 2, 7])));
        byte[] empty = Record(12, 2, Mesh([]));
        byte[] unknown = Record(13, 42, [1, 2, 3]);
        using var file = new MemoryStream(Gzip(Concat(first, second, empty, unknown)));

        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(file, "other.tsfodat"));
        Assert.Equal(TdbFileKind.LegacyReferenceSolids, TdbFile.DetectKind(file, "SOLIDS.TSFODAT"));
        var document = Assert.IsType<LegacyReferenceSolidsDocument>(TdbFile.Open(file, "solids.tsfodat"));
        Assert.Equal(1, document.UnsupportedRecordCount);
        Assert.Collection(document.Solids,
            solid =>
            {
                Assert.Equal((10u, Owner, 2u), (solid.Id, solid.ObjectId, solid.KindCode));
                Assert.Equal(Vertices, solid.Vertices);
                Assert.Collection(solid.Polygons,
                    polygon => AssertContour(polygon, null, 0, 1, 2, 3),
                    polygon => AssertContour(polygon, null, 1, 7, 2),
                    polygon => AssertContour(polygon, 0, 4, 5, 6),
                    polygon => AssertContour(polygon, 1, 5, 6, 4),
                    polygon => AssertContour(polygon, 1, 4, 6, 5));
            },
            solid =>
            {
                Assert.Equal((11u, Owner, 3u), (solid.Id, solid.ObjectId, solid.KindCode));
                Assert.Equal(Vertices, solid.Vertices);
                AssertContour(Assert.Single(solid.Polygons), null, 0, 2, 7);
            },
            solid =>
            {
                Assert.Equal(12u, solid.Id);
                Assert.Empty(solid.Polygons);
                Assert.Empty(solid.Vertices);
            });
    }

    [Fact]
    public void ReadsEmptyTables()
    {
        using var file = new MemoryStream(Gzip([]));
        Assert.Equal(TdbFileKind.LegacyReferenceSolids, TdbFile.DetectKind(file, "solids.tsfodat"));
        var document = Assert.IsType<LegacyReferenceSolidsDocument>(TdbFile.Open(file, "solids.tsfodat"));
        Assert.Empty(document.Solids);
        Assert.Equal(0, document.UnsupportedRecordCount);
    }

    [Fact]
    public void RejectsBadRecordSizesAndDuplicateKeys()
    {
        byte[] valid = Record(7, 2, Mesh([]));
        Reject(LegacyReferenceRecord(7, new byte[11]), 8);
        Reject(Replace(valid, 16, uint.MaxValue), 16);
        Reject(valid[..^1], 8);
        Reject(Record(7, 2, new byte[7]), 20);
        Reject(Concat(valid, Record(7, 3, Mesh([]))), valid.Length);
        using var damaged = new MemoryStream(Gzip(Replace(valid, 16, 0)));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(damaged, "solids.tsfodat"));
    }

    [Fact]
    public void RejectsBadMeshCountsNonFiniteVerticesAndIndices()
    {
        const int vertexStart = 28;
        int faceStart = vertexStart + Vertices.Length * 24;
        byte[] valid = Record(7, 2, Mesh(Vertices, Face([0, 1, 2], [4, 5, 6])));
        Reject(Replace(valid, 20, uint.MaxValue), vertexStart);
        Reject(Replace(valid, 24, uint.MaxValue), faceStart);
        Reject(Replace(valid, faceStart, uint.MaxValue), faceStart + 20);
        Reject(Replace(valid, faceStart + 4, 2), faceStart + 4);
        Reject(Replace(valid, faceStart + 4, uint.MaxValue), faceStart + 8);
        Reject(Replace(valid, faceStart + 8, (uint)Vertices.Length), faceStart + 8);
        Reject(Replace(valid, faceStart + 24, uint.MaxValue), faceStart + 24);
        Reject(Record(7, 2, Mesh([new(0, 1, double.NaN)])), vertexStart);
        Reject(Record(7, 2, Concat(Mesh([]), [5])), vertexStart);
    }

    private static byte[] Record(uint id, uint kind, byte[] payload) =>
        LegacyReferenceRecord(id, Concat(Le32(Owner), Le32(kind), Le32(payload.Length), payload));

    private static byte[] Mesh(ModelVector3D[] vertices, params byte[][] faces) =>
        Concat(Le32(vertices.Length), Le32(faces.Length),
            Concat(vertices.SelectMany(vertex => new[] { vertex.X, vertex.Y, vertex.Z })
                .Select(value => Le64(BitConverter.DoubleToUInt64Bits(value))).ToArray()), Concat(faces));

    private static byte[] Face(uint[] exterior, params uint[][] holes) =>
        Concat(Le32(holes.Length), Loop(exterior), Concat(holes.Select(Loop).ToArray()));

    private static byte[] Loop(uint[] indices) => Concat(Le32(indices.Length), Concat(indices.Select(Le32).ToArray()));

    private static byte[] Replace(byte[] data, int offset, uint value)
    {
        var updated = (byte[])data.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(updated.AsSpan(offset), value);
        return updated;
    }

    private static void AssertContour(LegacyReferencePolygon polygon, int? outer, params int[] indices)
    {
        Assert.Equal(outer, polygon.OuterContourIndex);
        Assert.Equal(indices, polygon.VertexIndices);
    }

    private static void Reject(byte[] bytes, long offset)
    {
        using var stream = new MemoryStream(Gzip(bytes));
        var exception = Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream, "solids.tsfodat"));
        Assert.Equal(offset, exception.Data[Internal.FormatError.OffsetKey]);
    }
}
