using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class GridDefinitionTests
{
    [Fact]
    public void ReadsActiveDefinitionsWithTheirStoredCoordinatesLabelsAndExtensions()
    {
        byte[] body = new byte[GridDefinitionRow.ExpectedRowSize];
        Le32(91).CopyTo(body, 0);
        Ascii("0 2*125").CopyTo(body, 36);
        Ascii("25 -5 +30").CopyTo(body, 1061);
        Ascii("-12.5 0 45").CopyTo(body, 2086);
        Ascii("X1 X2 X3").CopyTo(body, 3111);
        Ascii("Y1").CopyTo(body, 4136);
        Ascii("L0 L1 L2").CopyTo(body, 5161);
        body[6186] = 0xff;
        var extensions = new double[] { 1101, 1202, 1303, 1404, 1505, 1606 };
        for (int i = 0; i < extensions.Length; i++)
            Le64(BitConverter.DoubleToUInt64Bits(extensions[i])).CopyTo(body, 6192 + i * 8);
        var document = Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(GridDefinitionRow.TableKey, GridDefinitionRow.ExpectedRowSize, [1],
                (0x0C, body, 1, 7), (0x04, body, 7, 7))));

        var grid = Assert.Single(document.ReadGridDefinitions());
        Assert.Equal(new GridDefinitionRow(91, "0 2*125", "25 -5 +30", "-12.5 0 45", "X1 X2 X3", "Y1", "L0 L1 L2")
        {
            Extensions = new(1101, 1202, 1303, 1404, 1505, 1606),
        }, grid);
        Assert.Equal([new GridAxisPosition(0, "X1"), new GridAxisPosition(125, "X2"), new GridAxisPosition(250, "X3")],
            grid.GetAxisPositions(GridAxis.X));
        Assert.Equal([new GridAxisPosition(25, "Y1"), new GridAxisPosition(20, null), new GridAxisPosition(50, null)],
            grid.GetAxisPositions(GridAxis.Y));
        Assert.Equal([new GridAxisPosition(-12.5, "L0"), new GridAxisPosition(0, "L1"), new GridAxisPosition(45, "L2")],
            grid.GetAxisPositions(GridAxis.Z));
        Assert.Equal([grid, grid], document.ReadTables()[1].AsGridDefinitions());
    }

    [Theory]
    [InlineData("0*10")]
    [InlineData("5*")]
    [InlineData("2*3*4")]
    [InlineData("Infinity")]
    [InlineData("1e308 1e308")]
    public void InvalidOrNonfiniteCoordinateExpressionsThrow(string expression)
    {
        var definition = new GridDefinitionRow(1, expression, "", "", "", "", "");
        Assert.Throws<FormatException>(() => definition.GetAxisPositions(GridAxis.X).ToArray());
    }

    [Fact]
    public void LeavesRepeatsLazyAndAllowsUnlabelledPositions()
    {
        var definition = new GridDefinitionRow(1, "2147483647*10", "", "", "", "", "");

        Assert.Equal([new GridAxisPosition(10, null), new GridAxisPosition(20, null)],
            definition.GetAxisPositions(GridAxis.X).Take(2));
        Assert.Empty(definition.GetAxisPositions(GridAxis.Z));
    }

    [Fact]
    public void InvalidGridTableWidthReportsTheSectionOffset()
    {
        var document = Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(GridDefinitionRow.TableKey, 8, [1], (0x04, Counting(8), 1, 2))));

        var error = Assert.Throws<InvalidDataException>(() => document.ReadGridDefinitions());
        Assert.Equal(document.ReadTables()[1].Offset, error.Data["Offset"]);
    }

    [Fact]
    public void NonfiniteGridExtensionReportsTheFieldOffset()
    {
        byte[] body = new byte[GridDefinitionRow.ExpectedRowSize];
        Le64(BitConverter.DoubleToUInt64Bits(double.PositiveInfinity)).CopyTo(body, 6216);
        var db = Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(GridDefinitionRow.TableKey, body.Length, [1], (0x04, body, 1, 1))));

        var error = Assert.Throws<InvalidDataException>(() => db.ReadGridDefinitions());
        Assert.Equal(db.ReadTables()[1].Rows[0].Offset + 1 + 6216, error.Offset);
    }
}
