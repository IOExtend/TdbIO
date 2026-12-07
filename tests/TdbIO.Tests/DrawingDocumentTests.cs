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

    [Fact]
    public void SectionsKeepRowsInFileOrderAndIncludeEmptySections()
    {
        byte[] payload = DrawingWithSections();
        var drawing = Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
        var sections = drawing.ReadSections().ToArray();

        Assert.Collection(sections, section =>
        {
            Assert.Equal(33L, section.Offset);
            Assert.Equal(2u, section.Count);
            Assert.Equal(3u, section.RowSize);
            Assert.Equal(payload[41..49], section.Rows.ToArray());
        }, section =>
        {
            Assert.Equal(49L, section.Offset);
            Assert.Equal(0u, section.Count);
            Assert.Equal(9u, section.RowSize);
            Assert.Empty(section.Rows.ToArray());
        });
        Assert.Equal(sections, drawing.ReadSections().ToArray());
    }

    [Theory]
    [InlineData(31, 26)]
    [InlineData(33, 33)]
    [InlineData(37, 33)]
    [InlineData(48, 33)]
    public void CutSectionReportsItsOffset(int length, long offset) =>
        AssertInvalidSectionsAt(DrawingWithSections()[..length], offset);

    [Fact]
    public void InterleavedEnumerationsKeepValidSectionsBeforeMalformedTail()
    {
        byte[] payload = DrawingWithSections()[..53];
        var drawing = Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
        using var first = drawing.ReadSections().GetEnumerator();
        Assert.True(first.MoveNext());

        using var second = drawing.ReadSections().GetEnumerator();
        Assert.True(second.MoveNext());
        Assert.Equal(first.Current, second.Current);

        Assert.Equal(49L, Assert.Throws<InvalidDataException>(() => first.MoveNext()).Data["Offset"]);
        Assert.Equal(49L, Assert.Throws<InvalidDataException>(() => second.MoveNext()).Data["Offset"]);
        Assert.Equal(33L, drawing.ReadSections().First().Offset);
    }

    [Theory]
    [InlineData(26, 1)]
    [InlineData(37, 0)]
    [InlineData(45, 0)]
    public void MalformedSectionReportsItsOffset(int offset, byte value)
    {
        byte[] payload = DrawingWithSections();
        payload[offset] = value;
        AssertInvalidSectionsAt(payload, offset);
    }

    [Fact]
    public void OversizedSectionIsRejectedBeforeReadingRows()
    {
        byte[] payload = DrawingWithSections();
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(33), uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(37), uint.MaxValue);
        AssertInvalidSectionsAt(payload, 33);
    }

    private static byte[] DrawingWithSections() => Concat(
        DrawingPayload()[..26],
        [0, 0, 0, 0x80, 0, 0, 0],
        Le32(2), Le32(3), [4, 0x9A, 0x46, 0x52, 4, 0x2B, 0, 0xFE],
        Le32(0), Le32(9));

    private static void AssertInvalidSectionsAt(byte[] payload, long offset)
    {
        var drawing = Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadSections().ToArray());
        Assert.Equal(offset, error.Data["Offset"]);
    }

    private static void AssertInvalidAt(byte[] payload, long offset)
    {
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(new MemoryStream(Gzip(payload))));
        Assert.Equal(offset, error.Data["Offset"]);
    }
}
