using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingModelObjectLabelTests
{
    private const int SectionOffset = 26 + 7 + 28 * 8;
    private const int FirstRowOffset = SectionOffset + 8;
    private const int BodySize = 72;

    private static readonly Guid FirstGuid = Guid.Parse("01234567-89ab-cdef-9012-3456789abcde");
    private static readonly Guid SecondGuid = Guid.Parse("10325476-98ba-dcfe-0123-456789abcdef");
    private static readonly Guid ThirdGuid = Guid.Parse("fedcba98-7654-3210-fedc-ba9876543210");

    [Fact]
    public void ReadsStoredReferencePairsInRowOrder()
    {
        var drawing = Open(Concat(Prefix(), Le32(2), Le32(BodySize),
            Row(52, 34, 2, Pair(ThirdGuid, 301)), Row(51, 34, 3, Pair(Guid.Empty, 0))));

        var first = new DrawingModelObjectLabelReference(FirstGuid, 101);
        var second = new DrawingModelObjectLabelReference(SecondGuid, 201);
        Assert.Equal(
            [new DrawingModelObjectLabelLink(FirstRowOffset, 52, 34, 2, first, second, new(ThirdGuid, 301)),
             new DrawingModelObjectLabelLink(FirstRowOffset + BodySize + 1, 51, 34, 3, first, second, null)],
            drawing.ReadModelObjectLabelLinks());
    }

    [Fact]
    public void PreservesThirdPairWithOnlyOneZeroField()
    {
        var drawing = Open(Concat(Prefix(), Le32(2), Le32(BodySize),
            Row(52, 34, 2, Pair(Guid.Empty, 301)), Row(51, 34, 3, Pair(ThirdGuid, 0))));

        Assert.Equal<DrawingModelObjectLabelReference?>([new(Guid.Empty, 301), new(ThirdGuid, 0)],
            drawing.ReadModelObjectLabelLinks().Select(row => row.Third));
    }

    [Fact]
    public void EmptyModelObjectLabelSectionYieldsNoRows()
    {
        var drawing = Open(Concat(Prefix(), Le32(0), Le32(BodySize)));
        Assert.Empty(drawing.ReadModelObjectLabelLinks());
    }

    [Fact]
    public void InvalidModelObjectLabelWidthReportsTheWidthField()
    {
        var drawing = Open(Concat(Prefix(), Le32(0), Le32(BodySize - 1)));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadModelObjectLabelLinks().ToArray());
        Assert.Equal(SectionOffset + 4L, error.Data["Offset"]);
    }

    private static DrawingDocument Open(byte[] payload) =>
        Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));

    private static byte[] Prefix() => Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0],
        Concat(Enumerable.Repeat(Concat(Le32(0), Le32(7)), 28).ToArray()));

    private static byte[] Row(uint id, uint drawingObjectId, uint field9, byte[] third) =>
        Concat([4], Le32(id), Le32(drawingObjectId), Le32(field9), Pair(FirstGuid, 101), Pair(SecondGuid, 201), third);

    private static byte[] Pair(Guid guid, uint textHeadId) => Concat(guid.ToByteArray(bigEndian: true), Le32(textHeadId));
}
