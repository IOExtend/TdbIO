using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class TrimBimDocumentTests
{
    private static readonly Guid First = new("6af47f8e-d874-4538-80de-f584ef897136");
    private static readonly Guid Second = new("971e66a2-a01f-4f06-9a94-593b176261ce");

    [Fact]
    public void DetectsTrimBimAndReadsMixedEndianGuidsInOrder()
    {
        var payload = TrimBimPayload(First, Second);
        using var stream = new MemoryStream(payload);
        Assert.Equal(TdbFileKind.TrimBim, TdbFile.DetectKind(stream));
        Assert.Equal(0, stream.Position);

        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream, "cache.data"));
        Assert.Equal(2, document.ObjectGuidCount);
        Assert.Equal(new[] { First, Second }, document.ReadObjectGuids().ToArray());
        Assert.Equal(payload, document.Payload.ToArray());
    }

    [Fact]
    public void ReadsAnEmptyGuidVector()
    {
        using var stream = new MemoryStream(TrimBimPayload());
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        Assert.Equal(0, document.ObjectGuidCount);
        Assert.Empty(document.ReadObjectGuids());
        Assert.Empty(document.ReadObjectPlacements());
        Assert.Empty(document.ReadObjectRelations());
    }

    [Fact]
    public void ReadsPlacementsAndResolvesRelationshipIndicesInObjectOrder()
    {
        var parent = Placement(kind: 0, guidIndex: 1, x: 4.25);
        var child = Placement(kind: 0, guidIndex: 0, x: -7.125);
        var withoutGuid = Placement(kind: 4, guidIndex: 0, x: 2);
        var payload = TrimBimPayload([parent, child, withoutGuid],
            [Concat(Le32(0), Le32(1), Le32(6)), Concat(Le32(2), Le32(1), Le32(41))], [First, Second]);
        using var stream = new MemoryStream(payload);
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));

        var placements = document.ReadObjectPlacements().ToList();
        Assert.Equal([0, 1, 2], placements.Select(item => item.ObjectIndex));
        Assert.Equal([Second, (Guid?)First, null], placements.Select(item => item.ObjectGuid));
        Assert.Equal(new ModelVector3D(-7.125, 0, 3.5), placements[1].Origin);
        Assert.Equal(new ModelVector3D(0, 1, 0), placements[1].AxisX);
        Assert.Equal(new ModelVector3D(-1, 0, 0), placements[1].AxisY);
        Assert.Equal([new TrimBimObjectRelation(0, 1, 6), new TrimBimObjectRelation(2, 1, 41)],
            document.ReadObjectRelations().ToArray());
    }

    [Fact]
    public void RejectsAnInvalidGuidIndexOnlyWhenReadingPlacements()
    {
        using var stream = new MemoryStream(TrimBimPayload([Placement(0, 1, 0)], [], [First]));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        Assert.Equal(First, Assert.Single(document.ReadObjectGuids()));

        var error = Assert.Throws<InvalidDataException>(() => document.ReadObjectPlacements().ToArray());
        Assert.Equal(48L, error.Data["Offset"]);
    }

    [Fact]
    public void RejectsAnOutOfRangeRelationshipEndpoint()
    {
        var relation = Concat(Le32(0), Le32(1), Le32(2));
        using var stream = new MemoryStream(TrimBimPayload([Placement(0, 0, 2)], [relation], [First]));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var error = Assert.Throws<InvalidDataException>(() => document.ReadObjectRelations().ToArray());
        Assert.Equal(116L, error.Data["Offset"]);
    }

    [Fact]
    public void RejectsNonFinitePlacementCoordinates()
    {
        using var stream = new MemoryStream(TrimBimPayload([Placement(0, 0, double.PositiveInfinity)], [], [First]));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));

        var error = Assert.Throws<InvalidDataException>(() => document.ReadObjectPlacements().ToArray());
        Assert.Equal(60L, error.Data["Offset"]);
    }

    [Fact]
    public void AcceptsAnObjectWhoseVtableFollowsIt()
    {
        var payload = Concat(TrimBimPayload(First), [6, 0, 8, 0, 4, 0]);
        Le32(-52).CopyTo(payload, 16);
        using var stream = new MemoryStream(payload);
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        Assert.Equal(First, Assert.Single(document.ReadObjectGuids()));
    }

    [Theory]
    [InlineData(0, int.MaxValue)]
    [InlineData(16, int.MinValue)]
    [InlineData(20, 0)]
    [InlineData(24, 2)]
    [InlineData(36, -1)]
    [InlineData(48, int.MaxValue)]
    public void RejectsInvalidOffsetsAndVectorLengths(int offset, int value)
    {
        var payload = TrimBimPayload(First);
        Le32(value).CopyTo(payload, offset);
        using var stream = new MemoryStream(payload);
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream));
        Assert.True(error.Data.Contains("Offset"));
    }

    [Fact]
    public void RejectsAnInputAboveTheReadLimit()
    {
        var payload = TrimBimPayload(First);
        using var stream = new MemoryStream(payload);
        var error = Assert.Throws<InvalidDataException>(
            () => TdbFile.Open(stream, options: new TdbReadOptions { MaxUnpackedLength = payload.Length - 1 }));
        Assert.Contains("MaxUnpackedLength", error.Message);
    }

    private static byte[] Placement(int kind, int guidIndex, double x)
    {
        var body = new byte[64];
        Le32(kind).CopyTo(body, 0);
        Le32(guidIndex).CopyTo(body, 4);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(16), x);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(32), 3.5);
        BinaryPrimitives.WriteSingleLittleEndian(body.AsSpan(44), 1);
        BinaryPrimitives.WriteSingleLittleEndian(body.AsSpan(52), -1);
        return body;
    }
}
