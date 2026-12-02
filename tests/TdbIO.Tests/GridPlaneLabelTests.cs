using System.Text;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class GridPlaneLabelTests
{
    [Fact]
    public void ReadsActiveLabelsAndKeepsAllRowsAvailableToTheTableDecoder()
    {
        var document = Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]),
            LabelTable(LabelRow(0x0C, 161, Ascii("previous")), LabelRow(0x04, 161, Ascii("A1")),
                LabelRow(0x04, 98, []), LabelRow(0x0C, 125, Ascii("removed")))));

        Assert.Equal([new GridPlaneLabelRow(161, "A1"), new GridPlaneLabelRow(98, "")], document.ReadGridPlaneLabels());
        var table = Assert.Single(document.ReadTables(), section => section.Key == GridPlaneLabelRow.TableKey);
        Assert.Equal(["previous", "A1", "", "removed"], table.AsGridPlaneLabels().Select(row => row.Label));
        Assert.Equal(new GridPlaneLabelRow(161, "A1"), table.Rows[1].AsGridPlaneLabel());
    }

    [Fact]
    public void AppliesTheSuppliedEncodingWithinTheLabelField()
    {
        byte[] label = [0xe9, 0];
        var document = Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]), LabelTable(LabelRow(4, 161, label))),
            Encoding.Latin1);
        Assert.Equal(new GridPlaneLabelRow(161, "é"), Assert.Single(document.ReadGridPlaneLabels()));

        byte[] fullWidth = Enumerable.Repeat((byte)'X', 36).ToArray();
        var row = LabelRow(4, 98, fullWidth);
        Assert.Equal(new GridPlaneLabelRow(98, new string('X', 36)), GridPlaneLabelRow.Decode(row.Body, Encoding.Latin1));
    }

    [Fact]
    public void ReadsNoLabelsWithoutALabelTable()
    {
        var document = Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1])));
        Assert.Empty(document.ReadGridPlaneLabels());

        var textOnly = Db1Document.Create(Concat(XsteelHead(), IdMapBody([]),
            TextSectionBytes(ChainRows(1, 3, Ascii("sample")))));
        Assert.Empty(textOnly.ReadGridPlaneLabels());
    }

    [Fact]
    public void InvalidLabelRowWidthReportsTheSectionOffset()
    {
        var document = Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(GridPlaneLabelRow.TableKey, 8, [1], (0x04, Counting(8), 1, 2))));

        var error = Assert.Throws<InvalidDataException>(() => document.ReadGridPlaneLabels());
        Assert.Equal(document.ReadTables()[1].Offset, error.Data["Offset"]);
    }

    [Fact]
    public void InvalidLabelBytesReportTheirUnpackedFileOffset()
    {
        var document = Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]),
            LabelTable(LabelRow(4, 161, [0xff]))), new UTF8Encoding(false, true));
        long offset = document.ReadTables()[1].Rows[0].Offset;

        var error = Assert.Throws<InvalidDataException>(() => document.ReadGridPlaneLabels());
        Assert.Equal(offset + 5, error.Data["Offset"]);
    }

    private static byte[] LabelTable(params (byte Marker, byte[] Body, int A, int B)[] rows) =>
        Db1Section(GridPlaneLabelRow.TableKey, GridPlaneLabelRow.ExpectedRowSize, [1], rows);

    private static (byte Marker, byte[] Body, int A, int B) LabelRow(byte marker, uint id, byte[] label)
    {
        byte[] body = new byte[GridPlaneLabelRow.ExpectedRowSize];
        Le32(id).CopyTo(body, 0);
        label.CopyTo(body, 4);
        body[40] = 0xff;
        return (marker, body, 1, 2);
    }
}
