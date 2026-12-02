using System.Buffers.Binary;
using System.Text;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingLayoutTests
{
    private const int FirstRow = 38;

    [Theory]
    [InlineData("7.98", 144, 262u)]
    [InlineData("9.52", 168, 0u)]
    public void RecognisesBothLayoutsAndReadsTheirNamedRecords(string version, uint width, uint setType)
    {
        byte[] payload = DrawingLayoutPayload(version);
        using var stream = new MemoryStream(payload);
        Assert.Equal(TdbFileKind.DrawingLayout, TdbFile.DetectKind(stream, "unknown.bin"));
        var layout = Assert.IsType<DrawingLayoutDocument>(TdbFile.Open(stream));
        Assert.Equal(version, layout.Version);
        Assert.Equal(3, layout.HeaderEntryCount);
        Assert.Equal([810u, 812u, 813u], Enumerable.Range(0, layout.HeaderEntryCount).Select(layout.GetHeaderEntryId));
        Assert.Throws<ArgumentOutOfRangeException>(() => layout.GetHeaderEntryId(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => layout.GetHeaderEntryId(3));
        Assert.Equal(30, layout.ContentOffset);
        Assert.Equal(payload, layout.Payload.ToArray());
        Assert.Equal(payload[30..], layout.Content.ToArray());

        Assert.Equal([width, 176u], layout.ReadSections().Select(section => section.RowSize));
        Assert.Equal(
            [new DrawingLayoutSize(FirstRow, 974, 261, "Workshop", new DrawingSize(575.25, 315.5), 355),
             new DrawingLayoutSize(FirstRow + width + 1, 971, 260, "Default", null, 355)],
            layout.ReadSizes());
        Assert.Equal(new DrawingLayoutTableSet(FirstRow + 2 * (width + 1) + 8, 355, setType, "Details"),
            Assert.Single(layout.ReadTableSets()));
    }

    [Fact]
    public void APlainDrawingPrefixDoesNotMatchTheLayoutHeader()
    {
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(new MemoryStream(DrawingPayload())));
        Assert.Equal(TdbFileKind.Drawing, TdbFile.DetectKind(new MemoryStream(Gzip(DrawingPayload()))));
    }

    [Fact]
    public void ExcessiveHeaderCountIsAnUnknownKind()
    {
        byte[] payload = DrawingLayoutPayload("9.52");
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(12), uint.MaxValue);
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(new MemoryStream(payload)));
    }

    [Fact]
    public void LayoutUsesTheInputLengthLimit()
    {
        byte[] payload = DrawingLayoutPayload("9.52");
        Assert.Throws<InvalidDataException>(() => TdbFile.Open(new MemoryStream(payload),
            options: new TdbReadOptions { MaxUnpackedLength = payload.Length - 1 }));
    }

    [Fact]
    public void ATruncatedTableSetReportsTheSectionOffset()
    {
        byte[] payload = DrawingLayoutPayload("9.52")[..^1];
        var layout = Open(payload);
        var error = Assert.Throws<InvalidDataException>(() => layout.ReadTableSets().ToArray());
        Assert.Equal(376L, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(97, double.NaN)]
    [InlineData(105, 0)]
    public void MalformedSizeReportsTheFieldOffset(int field, double value)
    {
        byte[] payload = DrawingLayoutPayload("9.52");
        BinaryPrimitives.WriteDoubleLittleEndian(payload.AsSpan(FirstRow + field), value);
        var error = Assert.Throws<InvalidDataException>(() => Open(payload).ReadSizes().ToArray());
        Assert.Equal((long)FirstRow + field, error.Data["Offset"]);
    }

    [Fact]
    public void LayoutNamesUseTheConfiguredEncoding()
    {
        byte[] payload = DrawingLayoutPayload("9.52");
        payload[FirstRow + 13] = 0xE9;
        var error = Assert.Throws<InvalidDataException>(() => Open(payload).ReadSizes().ToArray());
        Assert.Equal(FirstRow + 13L, error.Data["Offset"]);

        var layout = Open(payload, new TdbReadOptions { TextEncoding = Encoding.Latin1 });
        Assert.Equal("\u00E9orkshop", layout.ReadSizes().First().Name);
    }

    private static DrawingLayoutDocument Open(byte[] payload, TdbReadOptions? options = null) =>
        Assert.IsType<DrawingLayoutDocument>(TdbFile.Open(new MemoryStream(payload), options: options));
}
