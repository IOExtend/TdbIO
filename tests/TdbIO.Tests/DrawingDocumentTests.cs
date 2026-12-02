using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingDocumentTests
{
    [Fact]
    public void OpenReadsTheHeaderAndKeepsTheUnpackedBytes()
    {
        byte[] payload = DrawingPayload();
        var drawing = Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
        Assert.Equal(TdbFileKind.Drawing, drawing.Kind);
        Assert.Equal("9.52", drawing.Version);
        Assert.Equal(2, drawing.HeaderEntryCount);
        Assert.Equal(513u, drawing.GetHeaderEntryId(0));
        Assert.Equal(1712u, drawing.GetHeaderEntryId(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => drawing.GetHeaderEntryId(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => drawing.GetHeaderEntryId(2));
        Assert.Equal(26, drawing.ContentOffset);
        Assert.Equal(payload[26..], drawing.Content.ToArray());
        Assert.Equal(payload, drawing.Payload.ToArray());
    }

    [Theory]
    [InlineData(11, 0)]
    [InlineData(15, 12)]
    [InlineData(25, 16)]
    public void CutHeaderReportsTheOffset(int length, long offset) =>
        AssertInvalidAt(DrawingPayload()[..length], offset);

    [Fact]
    public void ExcessiveEntryCountIsRejectedBeforeIndexing()
    {
        byte[] payload = DrawingPayload();
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(12), uint.MaxValue);
        AssertInvalidAt(payload, 16);
    }

    [Theory]
    [InlineData(20, 0)]
    [InlineData(25, 4)]
    public void UnexpectedFlagReportsTheOffset(int offset, byte flag)
    {
        byte[] payload = DrawingPayload();
        payload[offset] = flag;
        AssertInvalidAt(payload, offset);
    }

    private static void AssertInvalidAt(byte[] payload, long offset)
    {
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(new MemoryStream(Gzip(payload))));
        Assert.Equal(offset, error.Data["Offset"]);
    }
}
