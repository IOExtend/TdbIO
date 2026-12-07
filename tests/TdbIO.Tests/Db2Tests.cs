using Xunit;

namespace TdbIO.Tests;

public class Db2Tests
{
    private static byte[] Db2(params byte[][] records) => Synthetic.Concat(Synthetic.XsteelHead(0x80), Synthetic.Concat(records));

    [Fact]
    public void HeaderOnlyHasNoRecords()
    {
        var document = Db2Document.Create(Synthetic.XsteelHead(0x80, "2.50"));
        Assert.Empty(document.Records);
        Assert.Equal("2.50", document.Version);
        Assert.Equal(TdbFileKind.Db2, document.Kind);
        Assert.Equal(49, document.Payload.Length);
    }

    [Fact]
    public void RecordsAndRowsRoundTrip()
    {
        byte[] rows = [4, 1, 2, 3, 0x0C, 4, 5, 6];
        var document = Db2Document.Create(Db2(Synthetic.Db2Record(7, 0, 12, []), Synthetic.Db2Record(9, 2, 3, rows)));
        Assert.Equal(2, document.Records.Count);
        var (offset, key, count, rowSize, data) = document.Records[1];
        Assert.Equal(49 + 16, offset);
        Assert.Equal((9u, 2u, 3u), (key, count, rowSize));
        Assert.Equal(rows, data.ToArray());
        Assert.Equal(0, document.Records[0].Rows.Length);
    }

    [Fact]
    public void ReadsSeriesLabelsFromActiveRowsAndKeepsAllRowsRaw()
    {
        byte[] rows = Synthetic.Concat(
            SeriesRow(4, "UNIT/BAY/-12"u8, 12, 34, 56),
            SeriesRow(12, "DELETED/8"u8),
            SeriesRow(4, "PREFIX/NOT A NUMBER"u8),
            SeriesRow(4, "/2147483647"u8));
        byte[] bytes = Db2(Synthetic.Db2Record(22, 4, 80, rows),
            Synthetic.Db2Record(22, 1, 79, new byte[80]));
        using var stream = new MemoryStream(Synthetic.Gzip(bytes));
        var document = Assert.IsType<Db2Document>(TdbFile.Open(stream));

        Assert.Equal(rows, document.Records[0].Rows.ToArray());
        var series = document.ReadNumberingSeries();
        Assert.Equal(
            [
                new Db2NumberingSeries(61, "UNIT/BAY/-12", "UNIT/BAY", -12, 12, 34, 56),
                new Db2NumberingSeries(304, "/2147483647", "", int.MaxValue, 0, 0, 0),
            ],
            series);
        Assert.Equal((12u, 34u, 56u), (series[0].PartPosition, series[0].AssemblyPosition, series[0].ReinforcementPosition));

        static byte[] SeriesRow(byte marker, ReadOnlySpan<byte> label, int field52 = 0, int field56 = 0, int field72 = 0)
        {
            var row = new byte[81];
            row[0] = marker;
            label.CopyTo(row.AsSpan(1));
            Synthetic.Le32(field52).CopyTo(row, 53);
            Synthetic.Le32(field56).CopyTo(row, 57);
            Synthetic.Le32(field72).CopyTo(row, 73);
            return row;
        }
    }

    [Fact]
    public void InvalidSeriesLabelReportsItsAbsoluteOffset()
    {
        var row = new byte[81];
        row[0] = 4;
        new byte[] { (byte)'A', (byte)'B', 0x81, (byte)'/', (byte)'8' }.CopyTo(row, 1);
        var document = Db2Document.Create(Db2(Synthetic.Db2Record(21, 0, 0, []),
            Synthetic.Db2Record(22, 1, 80, row)));
        long offset = document.Records[1].Offset + 12 + 1 + 2;

        Assert.Equal(offset, Assert.Throws<InvalidDataException>(() => document.ReadNumberingSeries()).Offset);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(11)]
    public void ShortRemainderThrows(int left)
    {
        var bytes = Db2(Synthetic.Db2Record(1, 0, 4, []), new byte[left]);
        Assert.Equal(49 + 16, Assert.Throws<InvalidDataException>(() => Db2Document.Create(bytes)).Offset);
    }

    [Theory]
    [InlineData(0xFFFFFFFFu, 0xFFFFFFFFu)]
    [InlineData(1u, 0xFFFFFFFFu)]
    [InlineData(3u, 1u)]
    public void RowsPastTheEndThrow(uint count, uint rowSize)
    {
        var bytes = Db2(Synthetic.Db2Record(1, count, rowSize, [4, 0, 4, 0]));
        Assert.Equal(49, Assert.Throws<InvalidDataException>(() => Db2Document.Create(bytes)).Offset);
    }

    [Fact]
    public void BadTerminatorThrows()
    {
        var bytes = Db2(Synthetic.Db2Record(1, 1, 2, [4, 9, 9], terminator: 0x00BC6150));
        Assert.Equal(49 + 12 + 3, Assert.Throws<InvalidDataException>(() => Db2Document.Create(bytes)).Offset);
    }
}
