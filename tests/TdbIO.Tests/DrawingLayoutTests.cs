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

    [Fact]
    public void ReadsTheOptionAndFrameSections()
    {
        byte[] prefix = Concat(DrawingLayoutPayload("9.52"), Le32(0), Le32(580));
        var option = new byte[161];
        option[0] = 4;
        BinaryPrimitives.WriteUInt32LittleEndian(option.AsSpan(1), 328);
        BinaryPrimitives.WriteUInt32LittleEndian(option.AsSpan(5), 94);
        BinaryPrimitives.WriteUInt32LittleEndian(option.AsSpan(9), 12);
        BinaryPrimitives.WriteUInt32LittleEndian(option.AsSpan(13), 3);
        option.AsSpan(17, 128).Fill((byte)'q');
        BinaryPrimitives.WriteInt32LittleEndian(option.AsSpan(145), -48);
        BinaryPrimitives.WriteDoubleLittleEndian(option.AsSpan(153), 3.75);
        var frame = new byte[81];
        frame[0] = 4;
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(1), 329);
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(5), 95);
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(9), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(13), 7);
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(17), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(21), 0x80000008);
        BinaryPrimitives.WriteDoubleLittleEndian(frame.AsSpan(25), 1.5);
        BinaryPrimitives.WriteDoubleLittleEndian(frame.AsSpan(33), 2.5);
        BinaryPrimitives.WriteDoubleLittleEndian(frame.AsSpan(41), 3.5);
        BinaryPrimitives.WriteDoubleLittleEndian(frame.AsSpan(49), 4.5);

        var layout = Open(Concat(prefix, Le32(1), Le32(160), option, Le32(1), Le32(80), frame));
        DrawingLayoutOption storedOption = Assert.Single(layout.ReadOptions());
        Assert.Equal(new DrawingLayoutOption(prefix.Length + 8L, 94, 12, 3, new string('q', 128), -48, 3.75),
            storedOption);
        Assert.Equal(DrawingLayoutOptionValueType.Real, storedOption.ValueType);
        Assert.Equal(new DrawingLayoutFrame(prefix.Length + 16L + option.Length, 95, 2, 7, 1,
            0x80000008, 1.5, 2.5, 3.5, 4.5), Assert.Single(layout.ReadFrames()));
    }

    [Theory]
    [InlineData(1u, 1u, 63, 63u)]
    [InlineData(1u, 1u, 0, 0u)]
    [InlineData(1u, 1u, -2147483647, 0x80000001u)]
    [InlineData(2u, 1u, 63, null)]
    [InlineData(1u, 2u, 63, null)]
    [InlineData(1u, 3u, 63, null)]
    [InlineData(1u, 77u, 63, null)]
    public void DrawingTypeMaskUsesOnlyIntegerOptionOne(uint id, uint code, int value, uint? mask)
    {
        var option = new DrawingLayoutOption(0, 94, id, code, "", value, 0);

        Assert.Equal(code, (uint)option.ValueType);
        Assert.Equal(mask, option.DrawingTypeMask);
    }

    [Fact]
    public void OlderLayoutHasNoOptionOrFrameSection()
    {
        var layout = Open(Concat(DrawingLayoutPayload("7.98"), Le32(0), Le32(572)));
        Assert.Empty(layout.ReadOptions());
        Assert.Empty(layout.ReadFrames());
    }

    [Fact]
    public void RecognisesEmptyOptionAndFrameSections()
    {
        var layout = Open(Concat(DrawingLayoutPayload("9.52"), Le32(0), Le32(580),
            Le32(0), Le32(160), Le32(0), Le32(80)));
        Assert.Empty(layout.ReadOptions());
        Assert.Empty(layout.ReadFrames());
    }

    [Fact]
    public void MissingOptionsAndWrongFrameWidthReportTheirOffsets()
    {
        byte[] prefix = Concat(DrawingLayoutPayload("9.52"), Le32(0), Le32(580));
        var optionError = Assert.Throws<InvalidDataException>(() => Open(prefix).ReadOptions().ToArray());
        Assert.Equal((long)prefix.Length, optionError.Data["Offset"]);

        byte[] payload = Concat(prefix, Le32(0), Le32(160), Le32(0), Le32(79));
        var frameError = Assert.Throws<InvalidDataException>(() => Open(payload).ReadFrames().ToArray());
        Assert.Equal(prefix.Length + 12L, frameError.Data["Offset"]);
    }

    [Theory]
    [InlineData(true, 160)]
    [InlineData(false, 80)]
    public void InvalidOptionOrFrameTagReportsTheTagOffset(bool option, int width)
    {
        byte[] prefix = Concat(DrawingLayoutPayload("9.52"), Le32(0), Le32(580));
        if (!option) prefix = Concat(prefix, Le32(0), Le32(160));
        var row = new byte[width + 1];
        row[0] = 4;
        var layout = Open(Concat(prefix, Le32(1), Le32(width), row));

        var error = Assert.Throws<InvalidDataException>(() =>
        {
            if (option) layout.ReadOptions().ToArray();
            else layout.ReadFrames().ToArray();
        });
        Assert.Equal(prefix.Length + 9L, error.Data["Offset"]);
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
