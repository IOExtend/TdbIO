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
}
