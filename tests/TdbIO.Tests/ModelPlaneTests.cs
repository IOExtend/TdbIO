using System.Text;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ModelPlaneTests
{
    [Fact]
    public void ReadsActivePlanesWithoutGridLabels()
    {
        var document = Open(Plane(0x0C, 20, Ascii("Previous"), 2),
            Plane(4, 20, [0xe9, 0, 0xff], 17.5), Plane(4, 42, [], 0));

        var plane = new ModelPlaneRow(20, "é", 17.5);
        Assert.Equal([plane, new ModelPlaneRow(42, "", 0)], document.ReadModelPlanes());
        var section = Assert.Single(document.ReadTables(), table => table.Key == ModelPlaneRow.TableKey);
        Assert.Equal([new ModelPlaneRow(20, "Previous", 2), plane, new ModelPlaneRow(42, "", 0)],
            section.AsModelPlanes());
        Assert.Equal(plane, section.Rows[1].AsModelPlane());
        Assert.Equal(plane, ModelPlaneRow.Decode(section.Rows[1].Body.Span, Encoding.Latin1));
        Assert.Empty(document.ReadGridPlaneGeometry());
    }

    [Fact]
    public void MissingPlaneTableReturnsNoPlanes()
    {
        var document = Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1])));

        Assert.Empty(document.ReadModelPlanes());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void InvalidPlaneLengthReportsTheFieldOffset(double length)
    {
        var document = Open(Plane(4, 20, [], length));
        long offset = document.ReadTables()[1].Rows[0].Offset;

        var error = Assert.Throws<InvalidDataException>(() => document.ReadModelPlanes());
        Assert.Equal(offset + 265, error.Data["Offset"]);
    }

    [Fact]
    public void InvalidPlaneNameReportsTheFieldOffset()
    {
        var document = Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]),
            PlaneTable(Plane(4, 20, [0xff], 1))), new UTF8Encoding(false, true));
        long offset = document.ReadTables()[1].Rows[0].Offset;

        var error = Assert.Throws<InvalidDataException>(() => document.ReadModelPlanes());
        Assert.Equal(offset + 5, error.Data["Offset"]);
    }

    private static Db1Document Open(params (byte Marker, byte[] Body, int A, int B)[] rows) =>
        Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]), PlaneTable(rows)), Encoding.Latin1);

    private static byte[] PlaneTable(params (byte Marker, byte[] Body, int A, int B)[] rows) =>
        Db1Section(ModelPlaneRow.TableKey, ModelPlaneRow.ExpectedRowSize, [1], rows);

    private static (byte Marker, byte[] Body, int A, int B) Plane(byte marker, uint id, byte[] name, double length)
    {
        byte[] body = new byte[ModelPlaneRow.ExpectedRowSize];
        Le32(id).CopyTo(body, 0);
        name.CopyTo(body, 4);
        Le64(BitConverter.DoubleToUInt64Bits(length)).CopyTo(body, 264);
        return (marker, body, 1, 2);
    }
}
