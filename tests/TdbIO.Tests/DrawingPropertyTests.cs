using System.Buffers.Binary;
using System.Text;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingPropertyTests
{
    private const int NumericRow = 193;
    private const int TextRow = NumericRow + 2 * 38 + 2 * 8;

    [Fact]
    public void ReadsRawNumericKindsAndTextInFileOrder()
    {
        var drawing = Open(DrawingWithProperties(Ascii("North")));
        Assert.Equal(
            [new DrawingNumericProperty(NumericRow, 800u, 0u, "Index", 9),
             new DrawingNumericProperty(NumericRow + 38, 803u, 1u, "Spacing", -2.25)],
            drawing.ReadNumericProperties().ToArray());
        Assert.Equal(new DrawingTextProperty(TextRow, 901u, "Caption", "North"),
            Assert.Single(drawing.ReadTextProperties()));
        Assert.Null(drawing.ReadNextObjectId());
    }

    [Theory]
    [InlineData(0.0, 0u)]
    [InlineData(25.0, 25u)]
    [InlineData(uint.MaxValue, uint.MaxValue)]
    public void ReadsTheStoredCounterAsAnUnsignedInteger(double value, uint expected)
    {
        byte[] payload = DrawingWithProperties(Ascii("North"));
        PutCounter(payload, NumericRow, value);
        Assert.Equal(expected, Open(payload).ReadNextObjectId());
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(2.5)]
    [InlineData(4294967296.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void RejectsCounterValuesOutsideTheStoredIntegerDomain(double value)
    {
        byte[] payload = DrawingWithProperties(Ascii("North"));
        PutCounter(payload, NumericRow, value);
        CheckOffset(NumericRow + 9, () => Open(payload).ReadNextObjectId());
    }

    [Fact]
    public void RejectsARepeatedCounter()
    {
        byte[] payload = DrawingWithProperties(Ascii("North"));
        PutCounter(payload, NumericRow, 25);
        PutCounter(payload, NumericRow + 38, 42);
        CheckOffset(NumericRow + 38 + 17, () => Open(payload).ReadNextObjectId());
    }

    [Fact]
    public void TextValuesUseTheConfiguredEncoding()
    {
        byte[] payload = DrawingWithProperties([0xE9]);
        var defaultEncoding = Open(payload);
        CheckOffset(TextRow + 30, () => defaultEncoding.ReadTextProperties().ToArray());

        var latin1 = Open(payload, new TdbReadOptions { TextEncoding = Encoding.Latin1 });
        Assert.Equal("\u00E9", Assert.Single(latin1.ReadTextProperties()).Value);
    }

    [Fact]
    public void TextNamesUseAsciiWithAnyValueEncoding()
    {
        byte[] payload = DrawingWithProperties(Ascii("North"));
        payload[TextRow + 9] = 0xE9;
        var drawing = Open(payload, new TdbReadOptions { TextEncoding = Encoding.Latin1 });
        CheckOffset(TextRow + 9, () => drawing.ReadTextProperties().ToArray());
    }

    [Fact]
    public void MissingPropertySectionReportsTheEndOfTheFile()
    {
        byte[] payload = DrawingWithProperties(Ascii("North"))[..(TextRow - 8)];
        var drawing = Open(payload);
        Assert.Equal(2, drawing.ReadNumericProperties().Count());
        CheckOffset(payload.Length, () => drawing.ReadTextProperties().ToArray());
    }

    [Fact]
    public void UnexpectedNumericPropertyWidthReportsTheWidthField()
    {
        byte[] payload = DrawingWithProperties(Ascii("North"));
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(NumericRow - 4), 38u);
        payload[NumericRow + 39] = 4;
        var drawing = Open(payload);
        CheckOffset(NumericRow - 4, () => drawing.ReadNumericProperties().ToArray());
    }

    [Theory]
    [InlineData(true, NumericRow + 5, 2)]
    [InlineData(false, TextRow + 5, 1)]
    [InlineData(false, TextRow + 9, 0)]
    public void InvalidPropertiesReportTheFieldOffset(bool numeric, int offset, byte value)
    {
        byte[] payload = DrawingWithProperties(Ascii("North"));
        payload[offset] = value;
        var drawing = Open(payload);
        if (numeric)
            CheckOffset(offset, () => drawing.ReadNumericProperties().ToArray());
        else
            CheckOffset(offset, () => drawing.ReadTextProperties().ToArray());
    }

    private static DrawingDocument Open(byte[] payload, TdbReadOptions? options = null) =>
        Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload)), options: options));

    private static void CheckOffset(long offset, Action read)
    {
        var error = Assert.Throws<InvalidDataException>(read);
        Assert.Equal(offset, error.Data["Offset"]);
    }

    private static void PutCounter(byte[] payload, int row, double value)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(payload.AsSpan(row + 9), BitConverter.DoubleToUInt64Bits(value));
        Field(Ascii("gr_next_object_id"), 21).CopyTo(payload, row + 17);
    }

    private static byte[] DrawingWithProperties(byte[] value) => Concat(
        DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0],
        Concat(Enumerable.Repeat(Concat(Le32(0), Le32(7)), 19).ToArray()),
        Le32(2), Le32(37),
        [4], Le32(800), Le32(0), Le64((ulong)BitConverter.DoubleToInt64Bits(9)), Field(Ascii("Index"), 21),
        [4], Le32(803), Le32(1), Le64((ulong)BitConverter.DoubleToInt64Bits(-2.25)), Field(Ascii("Spacing"), 21),
        Le32(0), Le32(12),
        Le32(1), Le32(110), [4], Le32(901), Le32(2), Field(Ascii("Caption"), 21), Field(value, 81));

    private static byte[] Field(byte[] bytes, int width)
    {
        var value = new byte[width];
        bytes.CopyTo(value, 0);
        return value;
    }
}
