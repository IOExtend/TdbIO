using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingSizeTests
{
    private const int FirstRow = 97;
    private const int CopyRow = FirstRow + 53 + 2 * 8;

    [Theory]
    [InlineData(365.5, 185.25)]
    [InlineData(185.25, 365.5)]
    public void ReturnsDimensionsInStoredOrientation(double width, double height)
    {
        var drawing = Open(WithSize(width, height));
        Assert.Equal(new DrawingSize(width, height), drawing.ReadSize());
    }

    [Theory]
    [InlineData(0, double.NaN)]
    [InlineData(8, double.PositiveInfinity)]
    [InlineData(8, 0)]
    [InlineData(0, -1)]
    public void InvalidDimensionsReportTheFieldOffset(int field, double invalid)
    {
        byte[] payload = WithSize(300.5, 180.25);
        int offset = FirstRow + 17 + field;
        BinaryPrimitives.WriteDoubleLittleEndian(payload.AsSpan(offset), invalid);
        AssertInvalidAt(payload, offset);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void DifferentSizeCopyReportsTheFieldOffset(int field)
    {
        byte[] payload = WithSize(300.5, 180.25);
        int offset = CopyRow + 113 + field;
        BinaryPrimitives.WriteDoubleLittleEndian(payload.AsSpan(offset), 101);
        AssertInvalidAt(payload, offset);
    }

    [Fact]
    public void MissingSizeCopyReportsTheEndOfTheFile()
    {
        byte[] payload = WithSize(300.5, 180.25)[..(CopyRow - 8)];
        AssertInvalidAt(payload, payload.Length);
    }

    [Fact]
    public void UnexpectedSizeRowTagReportsTheTagOffset()
    {
        byte[] payload = WithSize(300.5, 180.25);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(CopyRow + 1), 270);
        AssertInvalidAt(payload, CopyRow + 1);
    }

    [Fact]
    public void WrongSizeSectionWidthReportsTheWidthField() =>
        AssertInvalidAt(WithSize(300.5, 180.25, firstWidth: 51), FirstRow - 4);

    [Fact]
    public void WrongSizeSectionCountReportsTheCountField() =>
        AssertInvalidAt(WithSize(300.5, 180.25, firstCount: 0), FirstRow - 8);

    private static DrawingDocument Open(byte[] payload) =>
        Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));

    private static void AssertInvalidAt(byte[] payload, long offset)
    {
        var drawing = Open(payload);
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadSize());
        Assert.Equal(offset, error.Data["Offset"]);
    }

    private static byte[] WithSize(double width, double height, int firstWidth = 52, int firstCount = 1)
    {
        byte[] first = SizeRow(firstWidth, 266, 17, width, height);
        byte[] copy = SizeRow(6148, 269, 113, width, height);
        return Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0],
            Concat(Enumerable.Repeat(Concat(Le32(0), Le32(7)), 7).ToArray()),
            Le32(firstCount), Le32(firstWidth), Concat(Enumerable.Repeat(first, firstCount).ToArray()),
            Le32(0), Le32(8), Le32(1), Le32(6148), copy);
    }

    private static byte[] SizeRow(int size, uint tag, int offset, double width, double height)
    {
        var row = new byte[size + 1];
        row[0] = 4;
        BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(1), tag);
        BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(offset), width);
        BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(offset + 8), height);
        return row;
    }
}
