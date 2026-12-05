using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingModelObjectReferenceTests
{
    private const int SectionOffset = 26 + 7 + 3 * 8;
    private const int FirstRowOffset = SectionOffset + 8;
    private const int BodySize = 664;

    [Fact]
    public void ReadsModelObjectGuidsAndViewNumbersInFileOrder()
    {
        byte[] guidBytes = [0x01, 0x23, 0x45, 0x67, 0x89, 0xab, 0xcd, 0xef,
            0x90, 0x12, 0x34, 0x56, 0x78, 0x9a, 0xbc, 0xde];
        var drawing = Open(Concat(Prefix(), Le32(2), Le32(BodySize),
            ReferenceRow(817, 19, guidBytes), ReferenceRow(714, 20, new byte[16])));

        Assert.Equal(
            [new DrawingModelObjectReference(FirstRowOffset, 817, 19, Guid.Parse("01234567-89ab-cdef-9012-3456789abcde")),
             new DrawingModelObjectReference(FirstRowOffset + BodySize + 1, 714, 20, Guid.Empty)],
            drawing.ReadModelObjectReferences());
    }

    [Fact]
    public void EmptyModelObjectReferenceSectionYieldsNoRows()
    {
        var drawing = Open(Concat(Prefix(), Le32(0), Le32(BodySize)));
        Assert.Empty(drawing.ReadModelObjectReferences());
    }

    [Fact]
    public void InvalidModelObjectReferenceWidthReportsTheWidthField()
    {
        var drawing = Open(Concat(Prefix(), Le32(0), Le32(BodySize - 1)));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadModelObjectReferences().ToArray());
        Assert.Equal(SectionOffset + 4L, error.Data["Offset"]);
    }

    [Fact]
    public void UnexpectedModelObjectReferenceTagReportsTheTagOffset()
    {
        byte[] payload = Concat(Prefix(), Le32(1), Le32(BodySize), ReferenceRow(817, 19, new byte[16]));
        payload[FirstRowOffset + 1] = 0;
        var error = Assert.Throws<InvalidDataException>(() => Open(payload).ReadModelObjectReferences().ToArray());
        Assert.Equal(FirstRowOffset + 1L, error.Data["Offset"]);
    }

    private static DrawingDocument Open(byte[] payload) =>
        Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));

    private static byte[] Prefix() => Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0],
        Concat(Enumerable.Repeat(Concat(Le32(0), Le32(7)), 3).ToArray()));

    private static byte[] ReferenceRow(uint id, uint viewNumber, byte[] guid) =>
        Concat([4], Le32(259), Le32(id), Le32(viewNumber), Le32(0), guid, new byte[BodySize + 1 - 33]);
}
