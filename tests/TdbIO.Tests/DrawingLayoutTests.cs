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

    [Theory]
    [InlineData("7.98", 572)]
    [InlineData("9.52", 580)]
    public void ReadsTableLinksAndKeepsAnUnresolvedSetIdentifier(string version, int width)
    {
        byte[] header = DrawingLayoutPayload(version);
        long firstRow = header.Length + 8L;
        string name = new('x', 88);
        byte[] payload = Concat(header, Le32(3), Le32(width),
            TableRow(width, 262, 390, name, 901, 0),
            TableRow(width, 263, 391, "Summary", 901, 390),
            TableRow(width, 263, 392, "Title", 355, 0));

        Assert.Equal(
            [new DrawingLayoutTable(firstRow, 390, 262, name, 901, null),
             new DrawingLayoutTable(firstRow + width + 1, 391, 263, "Summary", 901, 390),
             new DrawingLayoutTable(firstRow + 2 * (width + 1), 392, 263, "Title", 355, null)],
            Open(payload).ReadTables());
    }

    [Fact]
    public void MissingTableSectionReportsTheEndOfTheFile()
    {
        byte[] payload = DrawingLayoutPayload("9.52");
        var error = Assert.Throws<InvalidDataException>(() => Open(payload).ReadTables().ToArray());
        Assert.Equal((long)payload.Length, error.Data["Offset"]);
    }

    [Theory]
    [InlineData("7.98", 572, 262u)]
    [InlineData("9.52", 580, 263u)]
    public void ReadsTheStoredPlacementAndFlags(string version, int width, uint type)
    {
        byte[] header = DrawingLayoutPayload(version);
        byte[] row = TableRow(width, type, 391, "Summary", 355, 390);
        BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(281), 0.75);
        BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(289), -18.5);
        BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(297), 4.25);
        BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(305), 3);
        BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(309), 17);
        BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(569), 0x80000008);
        byte[] payload = Concat(header, Le32(1), Le32(width), row);

        var table = Assert.Single(Open(payload).ReadTables());
        Assert.Equal(0.75, table.Scale);
        Assert.Equal(-18.5, table.XOffset);
        Assert.Equal(4.25, table.YOffset);
        Assert.Equal(3u, table.TableCornerCode);
        Assert.Equal(17u, table.ReferenceCornerCode);
        Assert.Equal(0x80000008u, table.Flags);
    }

    [Fact]
    public void UnexpectedTableSectionWidthReportsTheWidthField()
    {
        byte[] header = DrawingLayoutPayload("9.52");
        byte[] payload = Concat(header, Le32(1), Le32(572), TableRow(572, 263, 390, "Summary", 355, 0));
        var error = Assert.Throws<InvalidDataException>(() => Open(payload).ReadTables().ToArray());
        Assert.Equal(header.Length + 4L, error.Data["Offset"]);
    }

    [Fact]
    public void InvalidTableTagReportsTheTagOffset()
    {
        byte[] header = DrawingLayoutPayload("9.52");
        byte[] payload = Concat(header, Le32(1), Le32(580), TableRow(580, 261, 390, "Summary", 355, 0));
        var error = Assert.Throws<InvalidDataException>(() => Open(payload).ReadTables().ToArray());
        Assert.Equal(header.Length + 9L, error.Data["Offset"]);
    }

    private static byte[] TableRow(int width, uint type, uint id, string name, uint set, uint reference)
    {
        var row = new byte[width + 1];
        row[0] = 4;
        BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(1), type);
        BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(5), id);
        Ascii(name).CopyTo(row, 13);
        BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(269), set);
        BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(273), reference);
        return row;
    }

    private static DrawingLayoutDocument Open(byte[] payload, TdbReadOptions? options = null) =>
        Assert.IsType<DrawingLayoutDocument>(TdbFile.Open(new MemoryStream(payload), options: options));
}
